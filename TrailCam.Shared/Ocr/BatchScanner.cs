using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace TrailCam.Shared.Ocr;

public sealed record ScanProgress(int Total, ScanRow? Row);
public sealed record ScanResult(IReadOnlyList<ScanRow> Rows, int Total, bool Cancelled, TimeSpan Elapsed);

public static class BatchScanner
{
    public static bool ValidWorkers(int count) => count is 1 or 2 or 4 or 8;

    public static string[] FindFiles(string root, bool recursive, CancellationToken token) =>
        FindRecordings(root, recursive, token).Select(f => f.FullName).ToArray();

    private static FileInfo[] FindRecordings(string root, bool recursive, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(root) || !Directory.Exists(root))
            throw new DirectoryNotFoundException("Choose an existing source folder.");
        var found = new List<FileInfo>();
        var enumeration = new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", enumeration))
        {
            token.ThrowIfCancellationRequested();
            if (file.Extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
                file.Extension.Equals(".avi", StringComparison.OrdinalIgnoreCase)) found.Add(file);
        }
        return found.OrderBy(p => p.FullName, StringComparer.Ordinal).ToArray();
    }
    public static ScanRow[] Order(IEnumerable<ScanRow> rows)
    {
        var sorted = rows.OrderByDescending(r => r.Ocr.Ok).ThenBy(r => r.Ocr.Timestamp, StringComparer.Ordinal)
            .ThenBy(r => r.OriginalPath, StringComparer.Ordinal).ToArray();
        var duplicates = sorted.Where(r => r.Ocr.Ok)
            .GroupBy(r => r.ProposedName, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return sorted.Select(r => r with { DuplicateProposedName = r.Ocr.Ok && duplicates.Contains(r.ProposedName) }).ToArray();
    }

    public static async Task<ScanResult> ScanAsync(OrganizerPreferences options,
        IProgress<ScanProgress>? progress, CancellationToken token,
        Func<string, CancellationToken, Task<OcrResult>>? read = null)
    {
        if (!ValidWorkers(options.Workers)) throw new ArgumentException("Workers must be 1, 2, 4 or 8.");
        if (TimestampSources.UsesOcr(options.TimestampSource) && !options.Crop.IsValid) throw new ArgumentException("Invalid crop settings.");
        var elapsed = Stopwatch.StartNew();
        int total = 0;
        var rows = new ConcurrentBag<ScanRow>();
        read ??= new OcrEngine(options).ReadTimestampAsync;
        try
        {
            FileInfo[] files = await Task.Run(() => FindRecordings(options.Source, options.Recursive, token), token).ConfigureAwait(false);
            total = files.Length;
            progress?.Report(new(total, null));
            await Parallel.ForEachAsync(files, new ParallelOptions
            {
                MaxDegreeOfParallelism = options.Workers,
                CancellationToken = token
            }, async (entry, ct) =>
            {
                string file = entry.FullName;
                OcrResult result;
                FileSnapshot? snapshot = null;
                try
                {
                    snapshot = FileSnapshot.FromInfo(entry);
                    result = await read(file, ct).ConfigureAwait(false);
                    if (result.Ok && snapshot != FileSnapshot.Read(file))
                        result = OcrResult.Failed("Recording changed during scan.");
                    if (result.Ok)
                        result = result with { ProposedName = Path.ChangeExtension(result.ProposedName, result.RecoveredAvi ? ".mp4" : Path.GetExtension(file).ToLowerInvariant()) };
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { result = OcrResult.Failed(ex.Message); }
                var row = new ScanRow(file, result, Snapshot: snapshot);
                rows.Add(row);
                progress?.Report(new(total, row));
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(Order(rows), total, true, elapsed.Elapsed); }
        return new(Order(rows), total, token.IsCancellationRequested, elapsed.Elapsed);
    }
}

public static class ScanCsv
{
    private static string Field(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    public static void Write(string path, IEnumerable<ScanRow> rows)
    {
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a .csv filename.");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temp, false, new UTF8Encoding(true)) { NewLine = "\r\n" })
            {
                writer.WriteLine("OriginalPath,DetectedTimestamp,ProposedName,Status,Error,TimestampSource,RawTimestamp,Note,DuplicateProposedName");
                foreach (var row in rows)
                    writer.WriteLine(string.Join(",", Field(row.OriginalPath), Field(row.Timestamp),
                        Field(row.ProposedName), row.Status, Field(row.Error), Field(row.TimestampSource), Field(row.RawTimestamp), Field(row.Note), row.DuplicateProposedName ? "True" : "False"));
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
