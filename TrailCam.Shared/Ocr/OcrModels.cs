using System.Globalization;
using System.Text.RegularExpressions;

namespace TrailCam.Shared.Ocr;

public sealed record CropRegion(int X = 980, int Y = 1000, int Width = 720, int Height = 75, int Threshold = 180)
{
    public bool IsValid => X >= 0 && Y >= 0 && Width >= 2 && Height >= 2 &&
        Threshold is >= 0 and <= 255;
    public string Filter()
    {
        if (!IsValid) throw new ArgumentException("Invalid crop or threshold.");
        return FormattableString.Invariant($"crop={Width}:{Height}:{X}:{Y},format=gray,lut=y='if(gt(val,{Threshold}),0,255)'");
    }
}
// Existing values must not change: older development settings serialize enums as integers.
public enum TimestampSource { OverlayOcr = 0, EmbeddedCreationTime = 1, Modified = 2, Created = 3, EmbeddedThenOcr = 4, OcrThenEmbedded = 5 }
public enum MetadataZone { Local = 0, Utc = 1, FixedOffset = 2, AsStored = 3 }

public sealed record CameraProfile(string Name, CropRegion Crop, TimestampSource TimestampSource,
    string OcrFormat, MetadataZone MetadataZone, int OffsetMinutes)
{
    public static CameraProfile Default => new("Misstech 1080p", new(), global::TrailCam.Shared.Ocr.TimestampSource.OverlayOcr,
        TimestampParser.DefaultFormat, global::TrailCam.Shared.Ocr.MetadataZone.Local, 0);

    public bool IsValid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 100 && Crop is { IsValid: true } &&
        Enum.IsDefined(TimestampSource) && Enum.IsDefined(MetadataZone) &&
        TimestampParser.ValidFormat(OcrFormat) && OffsetMinutes is >= -840 and <= 840;
    public OrganizerPreferences Apply(OrganizerPreferences p) => p with {
        Crop = Crop, TimestampSource = TimestampSource, OcrFormat = OcrFormat,
        MetadataZone = MetadataZone, OffsetMinutes = OffsetMinutes, ActiveProfile = Name };
    public static CameraProfile Capture(string name, OrganizerPreferences p) =>
        new(name, p.Crop, p.TimestampSource, p.OcrFormat, p.MetadataZone, p.OffsetMinutes);
    // Retain a named profile only when its saved recognition settings actually match.
    public static string MatchingName(OrganizerPreferences p, string? name) =>
        (p.Profiles ?? []).FirstOrDefault(q => q is { IsValid: true } &&
            string.Equals(q.Name, name, StringComparison.OrdinalIgnoreCase) &&
            q == Capture(q.Name, p))?.Name ?? "";

}

public sealed record OrganizerPreferences
{
    public string Source { get; init; } = "";
    public string Destination { get; init; } = "";
    public FileAction FileAction { get; init; } = global::TrailCam.Shared.Ocr.FileAction.Copy;
    public bool SourceNamedSubfolder { get; init; } = true;
    public string FFmpeg { get; init; } = "";
    public string Tesseract { get; init; } = "";
    public string FFprobe { get; init; } = "";
    public TimestampSource TimestampSource { get; init; } = global::TrailCam.Shared.Ocr.TimestampSource.OverlayOcr;
    public string OcrFormat { get; init; } = TimestampParser.DefaultFormat;
    public MetadataZone MetadataZone { get; init; } = global::TrailCam.Shared.Ocr.MetadataZone.Local;
    public int OffsetMinutes { get; init; }
    public string ActiveProfile { get; init; } = "Misstech 1080p";
    public CameraProfile[] Profiles { get; init; } = [CameraProfile.Default];
    public string TestVideo { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string ProbePath
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(FFprobe)) return FFprobe;
            string sibling = string.IsNullOrWhiteSpace(FFmpeg) ? "" : Path.Combine(Path.GetDirectoryName(FFmpeg) ?? "", "ffprobe.exe");
            if (Path.IsPathFullyQualified(sibling) && File.Exists(sibling)) return sibling;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string clean = dir.Trim().Trim('"');
                if (!Path.IsPathFullyQualified(clean)) continue;
                string candidate = Path.Combine(clean, "ffprobe.exe");
                if (File.Exists(candidate)) return candidate;
            }
            return sibling;
        }
    }

    public CropRegion Crop { get; init; } = new();
    public bool Recursive { get; init; } = true;
    public bool AutoScroll { get; init; } = true;
    public int Workers { get; init; } = 4;
}
public sealed record OcrResult(string Timestamp, string ProposedName, string Error, string Source = "", string Raw = "", string Note = "", bool RecoveredAvi = false)
{
    public bool Ok => Error.Length == 0 && Timestamp.Length > 0;
    public static OcrResult Failed(string error) => new("", "", error);
}
public sealed record ScanRow(string OriginalPath, OcrResult Ocr, bool DuplicateProposedName = false, FileSnapshot? Snapshot = null, string Operation = "", string TargetPath = "")
{
    public string FileName => Path.GetFileName(OriginalPath);
    public string Timestamp => Ocr.Timestamp;
    public string ProposedName => Ocr.ProposedName;
    public string Status => Ocr.Ok ? "OK" : "FAILED";
    public string Error => Ocr.Error;
    public string TimestampSource => Ocr.Source;
    public string RawTimestamp => Ocr.Raw;
    public string Duplicate => DuplicateProposedName ? "Duplicate" : "";
    public string Note => DuplicateProposedName
        ? (string.IsNullOrWhiteSpace(Ocr.Note) ? "" : Ocr.Note + " ") + "Duplicate proposed filename; flat-copy targets may conflict."
        : Ocr.Note;
}
public static class TimestampParser
{
    public const string DefaultFormat = "yyyy/MM/dd HH:mm:ss";
    private static readonly Regex Pattern = new(
        @"\A[ \t\r\n\f\v]*([0-9]{4})/([0-9]{2})/([0-9]{2})[ \t\r\n\f\v]*([0-9]{2})[ \t\r\n\f\v]*:[ \t\r\n\f\v]*([0-9]{2})[ \t\r\n\f\v]*:[ \t\r\n\f\v]*([0-9]{2})[ \t\r\n\f\v]*\z",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly string[] Tokens = ["yyyy","MM","dd","HH","hh","mm","ss","tt","M","d","H","h","m","s"];
    // Compile the explicit legacy token grammar, including variable-width fields.
    private static (Regex Regex, string[] Fields) CustomPattern(string? format)
    {
        if (string.IsNullOrWhiteSpace(format) || format.Length > 80) throw new ArgumentException("Invalid timestamp format length.");
        var fields = new List<string>();
        var pattern = new System.Text.StringBuilder(@"\A\s*");
        bool previous = false, variable = false;
        for (int i=0; i<format.Length;)
        {
            if (format[i] == ' ')
            {
                while (i<format.Length && format[i]==' ') i++;
                pattern.Append(@"\s+"); previous = false; continue;
            }
            var token = Tokens.FirstOrDefault(t => format.AsSpan(i).StartsWith(t.AsSpan(), StringComparison.Ordinal));
            if (token is not null)
            {
                bool single = token.Length == 1;
                if (previous && (single || variable)) throw new ArgumentException("Separate variable-width timestamp fields.");
                string field = token == "yyyy" ? "year" : token == "tt" ? "ampm" : token[0].ToString();
                if (fields.Contains(field)) throw new ArgumentException("Duplicate timestamp field.");
                fields.Add(field);
                pattern.Append(token == "tt" ? "([AaPp][Mm])" : token == "yyyy" ? "([0-9]{4})" : single ? "([0-9]{1,2})" : "([0-9]{2})");
                previous = true; variable = single; i += token.Length;
            }
            else
            {
                char c = format[i++];
                if (!"/-.:_T".Contains(c)) throw new ArgumentException("Unsupported timestamp format token.");
                pattern.Append(c == ':' ? @"\s*:\s*" : Regex.Escape(c.ToString()));
                previous = false;
            }
        }
        bool h12 = fields.Contains("h"), h24 = fields.Contains("H");
        if (!new[]{"year","M","d","m","s"}.All(fields.Contains) || h12 == h24 || fields.Contains("ampm") != h12)
            throw new ArgumentException("Format requires full date and time (h/hh requires tt).");
        return (new Regex(pattern.Append(@"\s*\z").ToString(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)), fields.ToArray());
    }
    public static bool ValidFormat(string? format)
    {
        if (format == DefaultFormat) return true;
        try { _ = CustomPattern(format); return true; }
        catch (ArgumentException) { return false; }
    }
    public static OcrResult FromDate(DateTime date) => new(
        date.ToString("yyyy'/'MM'/'dd HH':'mm':'ss", CultureInfo.InvariantCulture),
        date.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".mp4", "");
    public static OcrResult Parse(string raw, string format)
    {
        if (format == DefaultFormat) return Parse(raw);
        if (raw.Length > 256) return OcrResult.Failed("OCR timestamp too long");
        try
        {
            var (re, fields) = CustomPattern(format);
            var m = re.Match(raw);
            if (!m.Success) return OcrResult.Failed("Unrecognized OCR timestamp");
            int Number(string name) => int.Parse(m.Groups[Array.IndexOf(fields, name)+1].Value, CultureInfo.InvariantCulture);
            int hour;
            if (fields.Contains("h"))
            {
                int h = Number("h");
                if (h is < 1 or > 12) return OcrResult.Failed("Invalid 12-hour time");
                hour = h % 12 + (m.Groups[Array.IndexOf(fields, "ampm")+1].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? 12 : 0);
            }
            else hour = Number("H");
            int minute = Number("m"), second = Number("s");
            // Camera timestamps must use conventional clock values, even if
            // the platform accepts or normalizes leap seconds.
            if (hour is < 0 or > 23 || minute is < 0 or > 59 || second is < 0 or > 59)
                return OcrResult.Failed("Invalid clock time");
            return FromDate(new DateTime(Number("year"),Number("M"),Number("d"),hour,minute,second));
        }
        catch (ArgumentException ex) { return OcrResult.Failed(ex.Message); }
        catch (RegexMatchTimeoutException) { return OcrResult.Failed("OCR timestamp matching timed out."); }
    }
    public static OcrResult Parse(string raw)
    {
        var m = Pattern.Match(raw);
        if (!m.Success)
            return OcrResult.Failed("Unrecognized OCR timestamp: " + (raw.Length > 2000 ? raw[..2000] : raw));
        int hour = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        int minute = int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture);
        int second = int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture);
        if (hour > 23 || minute > 59 || second > 59)
            return OcrResult.Failed("Invalid clock time");
        string date = $"{m.Groups[1]}/{m.Groups[2]}/{m.Groups[3]}";
        string time = $"{m.Groups[4]}:{m.Groups[5]}:{m.Groups[6]}";
        string stamp = date + " " + time;
        if (!DateTime.TryParseExact(stamp, "yyyy'/'MM'/'dd HH':'mm':'ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return OcrResult.Failed("Invalid calendar date or time");
        return new(stamp, date.Replace('/', '-') + "_" + time.Replace(':', '-') + ".mp4", "");
    }
}
