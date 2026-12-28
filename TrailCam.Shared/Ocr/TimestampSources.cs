using System.Globalization;
using System.Text;

namespace TrailCam.Shared.Ocr;

public static class TimestampSources
{
    public static bool UsesOcr(TimestampSource source) => source is TimestampSource.OverlayOcr or TimestampSource.EmbeddedThenOcr or TimestampSource.OcrThenEmbedded;
    public static bool UsesMetadata(TimestampSource source) => source is TimestampSource.EmbeddedCreationTime or TimestampSource.EmbeddedThenOcr or TimestampSource.OcrThenEmbedded;
    public static string Label(TimestampSource source) => source switch {
        TimestampSource.OverlayOcr => "On-screen timestamp (OCR)",
        TimestampSource.EmbeddedCreationTime => "Embedded timestamp",
        TimestampSource.Modified => "File modification time",
        TimestampSource.Created => "File creation time",
        TimestampSource.EmbeddedThenOcr => "Embedded, then OCR",
        TimestampSource.OcrThenEmbedded => "OCR, then embedded",
        _ => "Unknown timestamp source"
    };

    public static OcrResult ReadFilesystem(string video, TimestampSource method, CancellationToken token, TimeZoneInfo? localZone = null)
    {
        token.ThrowIfCancellationRequested();
        string source = Label(method);
        try
        {
            if (method is not (TimestampSource.Created or TimestampSource.Modified))
                throw new ArgumentException("Not a filesystem timestamp source.");
            var file = new FileInfo(video);
            if (!file.Exists) throw new FileNotFoundException("Recording unavailable.");
            DateTime utc = method == TimestampSource.Created ? file.CreationTimeUtc : file.LastWriteTimeUtc;
            if (utc <= DateTime.FromFileTimeUtc(0)) throw new IOException("Filesystem timestamp unavailable.");
            var wall = TimeZoneInfo.ConvertTimeFromUtc(utc, localZone ?? TimeZoneInfo.Local);
            return TimestampParser.FromDate(wall) with {
                Source = source, Raw = TimestampParser.FromDate(utc).Timestamp + " UTC",
                Note = method == TimestampSource.Created ? "May represent copy or download time." : "May represent recording completion."
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return OcrResult.Failed(ex.Message) with { Source = source }; }
    }

    public static async Task<OcrResult> ReadAsync(TimestampSource method,
        Func<TimestampSource, CancellationToken, Task<OcrResult>> readSingle, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (method is not (TimestampSource.EmbeddedThenOcr or TimestampSource.OcrThenEmbedded))
            return await readSingle(method, token).ConfigureAwait(false);
        var first = method == TimestampSource.EmbeddedThenOcr ? TimestampSource.EmbeddedCreationTime : TimestampSource.OverlayOcr;
        var second = first == TimestampSource.EmbeddedCreationTime ? TimestampSource.OverlayOcr : TimestampSource.EmbeddedCreationTime;
        var primary = await readSingle(first, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (primary.Ok) return primary;
        var fallback = await readSingle(second, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        string firstLabel = string.IsNullOrEmpty(primary.Source) ? Label(first) : primary.Source;
        string secondLabel = string.IsNullOrEmpty(fallback.Source) ? Label(second) : fallback.Source;
        return fallback with {
            Note = $"Fallback after {firstLabel} failed: {primary.Error}. {fallback.Note}".Trim(),
            Error = fallback.Ok ? "" : $"{firstLabel}: {primary.Error}; {secondLabel}: {fallback.Error}"
        };
    }

    public static string ComparisonReport(string video, OcrResult ocr, OcrResult metadata, OcrResult created, OcrResult modified)
    {
        var text = new StringBuilder().AppendLine(video).AppendLine();
        foreach (var (method,result) in new[] {
            (TimestampSource.OverlayOcr, ocr),(TimestampSource.EmbeddedCreationTime, metadata),
            (TimestampSource.Created, created),(TimestampSource.Modified, modified) })
        {
            text.AppendLine(string.IsNullOrWhiteSpace(result.Source) ? Label(method) : result.Source);
            text.AppendLine(result.Ok ? $"  {result.Timestamp}\n  Proposed name: {Path.ChangeExtension(result.ProposedName, result.RecoveredAvi ? ".mp4" : Path.GetExtension(video).ToLowerInvariant())}" : "  FAILED: " + result.Error);
            if (!string.IsNullOrWhiteSpace(result.Raw)) text.AppendLine("  Raw: " + result.Raw);
            if (!string.IsNullOrWhiteSpace(result.Note)) text.AppendLine("  " + result.Note);
            text.AppendLine();
        }
        var successful = new[] { ocr, metadata, created, modified }.Where(r=>r.Ok).ToArray();
        if (ocr.Ok && metadata.Ok && ocr.Timestamp != metadata.Timestamp)
            text.AppendLine("WARNING: OCR and embedded timestamps disagree.");
        if (successful.Select(r=>r.Timestamp).Distinct().Count()>1)
            text.AppendLine("The available timestamp sources disagree.");
        text.AppendLine("Verify against the recording overlay. A valid date is not necessarily the recording date.");
        return text.ToString();
    }
}
