using System.Security.Cryptography;
using System.Text;

namespace TrailCam.Shared.Ocr;

public enum FileAction { Copy = 0, Rename = 1, Move = 2 }
public sealed record FileSnapshot(long Length, DateTime LastWriteUtc, DateTime CreationUtc)
{
    public static FileSnapshot Read(string path)
    {
        return FromInfo(new FileInfo(path));
    }
    public static FileSnapshot FromInfo(FileInfo f)
    {
        if (!f.Exists) throw new FileNotFoundException("Recording no longer exists.", f.FullName);
        return new(f.Length, f.LastWriteTimeUtc, f.CreationTimeUtc);
    }
}
public sealed record FilePlanItem(ScanRow Row, string Target, string Skip);
public sealed record FilePlan(FileAction Action, string Source, string Destination, IReadOnlyList<FilePlanItem> Items, OrganizerPreferences? RecoveryOptions = null);
public sealed record FileOperationProgress(int Index, ScanRow Row);
public sealed record FileOperationResult(IReadOnlyList<ScanRow> Rows, string LogPath, bool Cancelled, string Error);

public static class FileOperations
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool Within(string child, string root) =>
        Names.Equals(child, root) || child.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Conservative: reject reparse points including junctions/symlinks anywhere along paths.
    private static void CheckPath(string path)
    {
        for (string? p = path; p != null; p = Path.GetDirectoryName(p))
        {
            try
            {
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse point not supported for file operations: " + p);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            if (Path.GetDirectoryName(p) == p) break;
        }
    }
    public static string EffectiveDestination(OrganizerPreferences options)
    {
        if (options.FileAction == FileAction.Rename) return Full(options.Source);
        if (!Path.IsPathFullyQualified(options.Destination) || !Directory.Exists(options.Destination))
            throw new DirectoryNotFoundException("Choose an existing destination folder.");
        string root = Full(options.Source), dest = Full(options.Destination);
        if (options.SourceNamedSubfolder)
        {
            string name = Path.GetFileName(root);
            if (string.IsNullOrWhiteSpace(name)) throw new IOException("Choose a named source folder or disable source-named subfolders.");
            dest = Path.Combine(dest, name);
        }
        if (Within(dest, root)) throw new IOException("Choose a destination outside the source folder.");
        CheckPath(dest);
        return dest;
    }
    public static FilePlan Plan(OrganizerPreferences options, IReadOnlyList<ScanRow> rows)
    {
        if (!Enum.IsDefined(options.FileAction)) throw new ArgumentException("Invalid file operation.");
        if (!Path.IsPathFullyQualified(options.Source) || !Directory.Exists(options.Source))
            throw new DirectoryNotFoundException("Source folder is unavailable.");
        string root = Full(options.Source), dest = EffectiveDestination(options);
        CheckPath(root);
        var items = new List<FilePlanItem>();
        foreach (var row in rows)
        {
            string target = "", skip = "";
            if (!row.Ocr.Ok) skip = "Skipped: timestamp error";
            else if (row.Ocr.RecoveredAvi && options.FileAction != FileAction.Copy)
                skip = "Skipped: AVI recovery requires Copy to destination";
            else if (row.Snapshot is null) skip = "Skipped: scan snapshot missing";
            else
            {
                string original = Full(row.OriginalPath), name = row.ProposedName;
                if (!Within(original, root) || Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !(row.Ocr.RecoveredAvi ? Names.Equals(Path.GetExtension(original), ".avi") && Names.Equals(Path.GetExtension(name), ".mp4") : Names.Equals(Path.GetExtension(name), Path.GetExtension(original))) || string.IsNullOrWhiteSpace(name))
                    skip = "Skipped: unsafe path or name";
                else
                {
                    target = Path.Combine(options.FileAction == FileAction.Rename ? Path.GetDirectoryName(original)! : dest, name);
                    if (Names.Equals(original, target)) skip = "Already named";
                    else if (File.Exists(target) || Directory.Exists(target)) skip = "Skipped: target exists";
                }
            }
            items.Add(new(row, target, skip));
        }
        // Never let arbitrary scan/sort order choose the winner of a collision.
        var duplicateTargets = items.Where(i => i.Target.Length > 0).GroupBy(i => i.Target, Names)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(Names);
        return new(options.FileAction, root, dest, items.Select(i =>
            i.Skip.Length == 0 && duplicateTargets.Contains(i.Target) ? i with { Skip = "Skipped: duplicate target" } : i).ToArray(), options);
    }

    public static async Task<FileOperationResult> ExecuteAsync(FilePlan plan, string logPath,
        IProgress<FileOperationProgress>? progress, CancellationToken token)
    {
        var rows = plan.Items.Select(i => i.Row with { Operation = "Not processed", TargetPath = i.Target }).ToArray();
        bool cancelled = false;
        string error = "";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            using var log = new StreamWriter(new FileStream(logPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(true));
            log.WriteLine("Action,OriginalPath,TargetPath,Result"); log.Flush();
            void Write(FilePlanItem item, string status)
            {
                static string Q(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
                log.WriteLine(string.Join(",", plan.Action.ToString(), Q(item.Row.OriginalPath), Q(item.Target), Q(status)));
                log.Flush();
            }
            token.ThrowIfCancellationRequested();
            if (plan.Action != FileAction.Rename && plan.Items.Any(i => i.Skip.Length == 0))
            { CheckPath(plan.Destination); Directory.CreateDirectory(plan.Destination); CheckPath(plan.Destination); }
            for (int i = 0; i < plan.Items.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var item = plan.Items[i]; string status = item.Skip;
                if (status.Length == 0)
                {
                    Write(item, "START");
                    try
                    {
                        CheckPath(item.Row.OriginalPath); CheckPath(item.Target);
                        if (item.Row.Snapshot != FileSnapshot.Read(item.Row.OriginalPath))
                            status = "Skipped: source changed since scan";
                        else if (File.Exists(item.Target) || Directory.Exists(item.Target))
                            status = "Skipped: target exists";
                        else if (item.Row.Ocr.RecoveredAvi)
                            status = await CopyRecoveredAsync(item, plan, token).ConfigureAwait(false);
                        else if (plan.Action == FileAction.Rename)
                        {
                            token.ThrowIfCancellationRequested();
                            File.Move(item.Row.OriginalPath, item.Target, overwrite: false);
                            status = "Renamed";
                        }
                        else status = await CopyAsync(item, plan.Action == FileAction.Move, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { rows[i] = rows[i] with { Operation = "Cancelled" }; Write(item, "Cancelled"); throw; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidDataException or TimeoutException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
                    { status = "Failed: " + ex.Message; }
                }
                rows[i] = rows[i] with { Operation = status };
                Write(item, status);
                progress?.Report(new(i, rows[i]));
            }
        }
        catch (OperationCanceledException) { cancelled = true; }
        catch (Exception ex) { error = ex.Message; }
        return new(rows, File.Exists(logPath) ? logPath : "", cancelled, error);
    }

    private static async Task<string> CopyRecoveredAsync(FilePlanItem item, FilePlan plan, CancellationToken token)
    {
        if (plan.Action != FileAction.Copy || plan.RecoveryOptions is not { } options)
            return "Skipped: AVI recovery requires Copy to destination";
        string source = item.Row.OriginalPath, target = item.Target;
        string work = Directory.CreateTempSubdirectory("TCO-avi-").FullName;
        string staged = Path.Combine(Path.GetDirectoryName(target)!, ".trailcam-" + Guid.NewGuid().ToString("N") + ".partial");
        bool owns = false;
        try
        {
            using var guard = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (item.Row.Snapshot != FileSnapshot.Read(source)) return "Skipped: source changed since scan";
            string recovered = await AviRecovery.RecoverIfSupportedAsync(source, work, options, token).ConfigureAwait(false)
                ?? throw new IOException("AVI no longer matches the supported recovery signature.");
            using (var input = File.OpenRead(recovered))
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
            {
                owns = true;
                await input.CopyToAsync(stream, token).ConfigureAwait(false);
                await stream.FlushAsync(token).ConfigureAwait(false);
            }
            if (new FileInfo(staged).Length != new FileInfo(recovered).Length) throw new IOException("Recovered copy length mismatch.");
            if (item.Row.Snapshot != FileSnapshot.Read(source)) return "Skipped: source changed since scan";
            File.SetCreationTimeUtc(staged, item.Row.Snapshot!.CreationUtc);
            File.SetLastWriteTimeUtc(staged, item.Row.Snapshot.LastWriteUtc);
            CheckPath(target);
            token.ThrowIfCancellationRequested();
            File.Move(staged, target, overwrite: false); owns = false;
            return "Recovered MP4";
        }
        finally
        {
            if (owns) try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<string> CopyAsync(FilePlanItem item, bool move, CancellationToken token)
    {
        string source = item.Row.OriginalPath, target = item.Target;
        string temp = Path.Combine(Path.GetDirectoryName(target)!, ".trailcam-" + Guid.NewGuid().ToString("N") + ".partial");
        bool ownsTemp = false;
        try
        {
            // Hold source open without write/delete sharing during copy and verification.
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                if (item.Row.Snapshot != FileSnapshot.Read(source)) return "Skipped: source changed since scan";
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    ownsTemp = true;
                    await input.CopyToAsync(output, 1024 * 1024, token).ConfigureAwait(false);
                    await output.FlushAsync(token).ConfigureAwait(false);
                    // Ordinary copy retains the original; allow Windows cache/writeback like 1.x.
                    // Move still forces staged bytes to stable storage before verification/deletion.
                    if (move) output.Flush(true);
                }
                if (new FileInfo(temp).Length != input.Length) throw new IOException("Staged copy length mismatch.");
                if (move)
                {
                    input.Position = 0;
                    var originalHash = await SHA256.HashDataAsync(input, token).ConfigureAwait(false);
                    using var verify = File.OpenRead(temp);
                    var copiedHash = await SHA256.HashDataAsync(verify, token).ConfigureAwait(false);
                    if (!originalHash.SequenceEqual(copiedHash)) throw new IOException("Staged copy verification failed.");
                }
                token.ThrowIfCancellationRequested();
                File.SetCreationTimeUtc(temp, item.Row.Snapshot!.CreationUtc);
                File.SetLastWriteTimeUtc(temp, item.Row.Snapshot.LastWriteUtc);
                CheckPath(target);
                File.Move(temp, target, overwrite: false); ownsTemp = false;
            }
            if (!move) return "Copied";
            // If cancellation or removal failure occurs after publication, keep both copies.
            if (token.IsCancellationRequested) return "Copied; source retained (cancelled)";
            try
            {
                using var final = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (final.Length != item.Row.Snapshot!.Length || FileSnapshot.Read(source) != item.Row.Snapshot)
                    return "Copied; source retained (changed)";
                using (var original = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var sourceHash = await SHA256.HashDataAsync(original, token).ConfigureAwait(false);
                    var targetHash = await SHA256.HashDataAsync(final, token).ConfigureAwait(false);
                    if (!sourceHash.SequenceEqual(targetHash)) return "Copied; source retained (verification mismatch)";
                }
                if (token.IsCancellationRequested || FileSnapshot.Read(source) != item.Row.Snapshot)
                    return "Copied; source retained (cancelled or changed)";
                File.Delete(source);
                return "Moved";
            }
            catch (OperationCanceledException) { return "Copied; source retained (cancelled)"; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { return "Copied; source retained: " + ex.Message; }
        }
        finally
        {
            if (ownsTemp) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
