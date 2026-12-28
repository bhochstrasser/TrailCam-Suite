using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrailCam.Shared.Ocr;

public static class MetadataTimestamp
{
    public static OcrResult Parse(string json, MetadataZone zone, int offsetMinutes, TimeZoneInfo? localZone = null)
    {
        string source = "Embedded timestamp", raw = "", note = "Creation time may represent transfer rather than recording.";
        try
        {
            using var doc = JsonDocument.Parse(json);
            string? Creation(JsonElement element) => element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Object &&
                tags.TryGetProperty("creation_time", out var time) && time.ValueKind == JsonValueKind.String ? time.GetString() : null;
            var candidates = new List<(string Source, string Value)>();
            if (doc.RootElement.TryGetProperty("format", out var format) && Creation(format) is { Length: > 0 } container)
                candidates.Add(("Embedded: container", container));
            if (doc.RootElement.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
            {
                foreach (string kind in new[] { "video", "audio" })
                    foreach (var stream in streams.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.Object &&
                        s.TryGetProperty("codec_type", out var type) && type.GetString() == kind)
                        .OrderBy(s => s.TryGetProperty("index", out var index) && index.TryGetInt32(out int n) ? n : int.MaxValue))
                        if (Creation(stream) is { Length: > 0 } tag)
                            candidates.Add(($"Embedded: {kind} stream {(stream.TryGetProperty("index", out var index) ? index.ToString() : "?")}",tag));
            }
            if (candidates.Count == 0) throw new ArgumentException("No embedded creation_time tag found.");
            (source, raw) = candidates[0];
            if (candidates.Skip(1).Any(c=>c.Value != raw)) note += " Other creation_time tags differ.";
            var match = Regex.Match(raw.Trim(), @"\A([0-9]{4}-[0-9]{2}-[0-9]{2})[T ]([0-9]{2}:[0-9]{2}:[0-9]{2})(?:\.[0-9]+)?(?:(Z|z)|([+-])([0-9]{2}):?([0-9]{2}))?\z",
                RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value+" "+match.Groups[2].Value,
                "yyyy-MM-dd HH':'mm':'ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var wall))
                throw new ArgumentException("Invalid embedded creation_time.");
            int? sourceOffset = match.Groups[3].Success ? 0 : null;
            if (match.Groups[4].Success)
            {
                int hours = int.Parse(match.Groups[5].Value,CultureInfo.InvariantCulture);
                int minutes = int.Parse(match.Groups[6].Value,CultureInfo.InvariantCulture);
                int total = hours*60+minutes;
                if (minutes>59 || total>840) throw new ArgumentException("Invalid embedded timezone offset.");
                sourceOffset = match.Groups[4].Value=="-" ? -total : total;
            }
            if (zone != MetadataZone.AsStored)
            {
                if (sourceOffset is null) throw new ArgumentException("Embedded timestamp has no explicit timezone; use As stored.");
                var instant = new DateTimeOffset(wall, TimeSpan.FromMinutes(sourceOffset.Value));
                wall = zone switch {
                    MetadataZone.Local => TimeZoneInfo.ConvertTime(instant, localZone ?? TimeZoneInfo.Local).DateTime,
                    MetadataZone.Utc => instant.UtcDateTime,
                    MetadataZone.FixedOffset when offsetMinutes is >= -840 and <= 840 => instant.ToOffset(TimeSpan.FromMinutes(offsetMinutes)).DateTime,
                    _ => throw new ArgumentException("Invalid metadata timezone or offset.")
                };
            }
            return TimestampParser.FromDate(wall) with { Source = source, Raw = raw, Note = note };
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or RegexMatchTimeoutException)
        { return OcrResult.Failed("Metadata could not be read: " + ex.Message) with { Source = source, Raw = raw, Note = note }; }
    }

    public static async Task<OcrResult> ReadAsync(string video, OrganizerPreferences options, CancellationToken token)
    {
        try
        {
            var result = await ProcessRunner.CheckedAsync(options.ProbePath,
                ["-v", "error", "-show_entries", "format_tags=creation_time:stream=index,codec_type:stream_tags=creation_time", "-of", "json", video], token).ConfigureAwait(false);
            return Parse(result.Stdout, options.MetadataZone, options.OffsetMinutes);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { return OcrResult.Failed(ex.Message) with { Source = "Embedded timestamp" }; }
    }
}
