using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TrailCam.Shared.Editor;

// Same size + Windows FILETIME identity as TCE 1.x. This is a metadata
// fingerprint, not a content hash. Never silently accept changed metadata.
public readonly record struct SourceFingerprint(long Bytes, long FileTime)
{
    public static SourceFingerprint? Read(string path)
    {
        try
        {
            var f = new FileInfo(path);
            return f.Exists ? new(f.Length, f.LastWriteTimeUtc.ToFileTimeUtc()) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return null; }
    }
    public bool Matches(string path) => Read(path) == this;
}
public sealed record SessionRecording(string Path, SourceFingerprint Fingerprint, EditPlan Plan);
public sealed record LegacyRenderOptions(int Encoder = 0, int Workers = 1, int Quality = 0,
    string CustomMbps = "6", bool Completed = false, string LastReport = "",
    long RenderMs = 0, ulong OutputBytes = 0, bool OutputKnown = false);
public sealed record EditorSession(int Format, QueueOrder Order, string Destination, int Selected, long Playhead,
    bool Muted, long ReviewMs, SessionRecording[] Recordings, LegacyRenderOptions Render);

public static class EditorSessionCodec
{
    public const int MaxBytes = 32 * 1024 * 1024;
    private const long MaxDuration = 86_400_000;
    private const long MaxElapsed = 315_360_000_000;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static void Check(bool valid, string detail = "") 
    {
        if (!valid) throw new InvalidDataException("Invalid or unsupported TCE session." + (detail.Length == 0 ? "" : " " + detail));
    }
    private static bool TextValid(string value, int max) => value.Length < max && !value.Contains('\0');
    private static void ValidatePlan(EditPlan p)
    {
        Check(p.Length >= 0 && p.Length <= MaxDuration && p.BufferSeconds is >= 0 and <= 5);
        bool Mark(long? t) => t is null || t >= 0 && t <= p.Length;
        Check(Mark(p.Arrival) && Mark(p.Departure) && Mark(p.PendingGap));
        Check(!p.Gaps.IsDefault && p.Gaps.Length <= 1000 && p.ActiveGap >= -1 &&
            p.ActiveGap < p.Gaps.Length && (p.ActiveGap < 0 || p.PendingGap is null));
        Check(p.Gaps.All(g => g.Start >= 0 && g.End > g.Start && g.End <= p.Length));
        Check(Enum.IsDefined(p.Decision));
        if (p.Length == 0) Check(p.Decision == ReviewDecision.Pending && !p.HasMarks);
        else Check(p.Segments().Count > 0);
        if (p.Decision == ReviewDecision.Approved) Check(p.PendingGap is null);
    }
    public static void Validate(EditorSession s)
    {
        Check(s.Format is >= 1 and <= 4 && Enum.IsDefined(s.Order));
        Check(s.Recordings.Length is > 0 and <= ReviewQueue.Maximum &&
            s.Selected >= 0 && s.Selected < s.Recordings.Length);
        Check(s.Playhead >= 0 && s.Playhead <= s.Recordings[s.Selected].Plan.Length);
        Check(TextValid(s.Destination, 32768) && TextValid(s.Render.LastReport, 65536));
        Check(s.ReviewMs is >= 0 and <= MaxElapsed && s.Render.RenderMs is >= 0 and <= MaxElapsed);
        Check(s.Render.Encoder is >= 0 and <= 1 && s.Render.Workers is >= 0 and <= 2 &&
            s.Render.Quality is >= 0 and <= 6 && System.Text.RegularExpressions.Regex.IsMatch(s.Render.CustomMbps, @"\A[0-9]+(?:\.[0-9]{1,3})?\z") && s.Render.CustomMbps.Length <= 7 && decimal.TryParse(s.Render.CustomMbps, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var rate) && rate is >= 0.1m and <= 100m);
        var seen = new HashSet<string>(ReviewQueue.Paths);
        foreach (var r in s.Recordings)
        {
            Check(r.Path.Length > 0 && TextValid(r.Path, 32768) && seen.Add(r.Path) &&
                string.Equals(Path.GetExtension(r.Path), ".mp4", StringComparison.OrdinalIgnoreCase));
            Check(r.Fingerprint.Bytes >= 0 && r.Fingerprint.FileTime >= 0);
            ValidatePlan(r.Plan);
            if (s.Render.Completed) Check(r.Plan.Decision != ReviewDecision.Pending);
        }
    }
    public static void ValidateAbsolutePaths(EditorSession s)
    {
        Check(s.Destination.Length == 0 || Path.IsPathFullyQualified(s.Destination), "Output folder must be absolute.");
        var seen = new HashSet<string>(ReviewQueue.Paths);
        foreach (var r in s.Recordings)
            Check(Path.IsPathFullyQualified(r.Path) && seen.Add(Path.GetFullPath(r.Path)), "Source paths must be absolute and unique.");
    }
    // v1 has no statistics, v2 adds statistics, v3 adds queue order,
    // v4 supports descending order. Never downgrade an in-place save.
    public static int WriteFormat(QueueOrder order, int minimum = 2) =>
        Math.Max(Math.Max(2, minimum), order == QueueOrder.Name ? 2 :
            order is QueueOrder.NameDown or QueueOrder.DateDown ? 4 : 3);

    public static byte[] Encode(EditorSession session, int minimum = 2)
    {
        Validate(session);
        int format = WriteFormat(session.Order, minimum);
        Check(format <= 4);
        var s = session;
        var b = new StringBuilder();
        void Line(FormattableString line) => b.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');
        void Quoted(string value) => b.Append('"').Append(value.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"').Append('\n');
        static int Bool(bool value) => value ? 1 : 0;
        Line($"TCE_SESSION {format}");
        if (format >= 3) Line($"{(int)s.Order}");
        Quoted(s.Destination);
        Line($"{s.Selected} {s.Playhead} {Bool(s.Muted)} {s.Render.Encoder} {s.Render.Workers} {s.Render.Quality} {Bool(s.Render.Completed)}");
        Quoted(s.Render.CustomMbps); Quoted(s.Render.LastReport);
        Line($"{s.ReviewMs} {s.Render.RenderMs} {s.Render.OutputBytes} {Bool(s.Render.OutputKnown)}");
        Line($"{s.Recordings.Length}");
        foreach (var r in s.Recordings)
        {
            var p = r.Plan;
            Quoted(r.Path); Line($"{r.Fingerprint.Bytes} {r.Fingerprint.FileTime}");
            Line($"{p.Length} {p.BufferMilliseconds} {p.Arrival ?? -1} {p.Departure ?? -1} {p.ActiveGap} {p.PendingGap ?? -1} {(int)p.Decision} {Bool(p.Touched)} {p.Gaps.Length}");
            foreach (var g in p.Gaps) Line($"{g.Start} {g.End}");
        }
        b.Append("END\n");
        byte[] bytes = Utf8.GetBytes(b.ToString());
        Check(bytes.Length <= MaxBytes, "File exceeds 32 MiB.");
        return bytes;
    }

    public static EditorSession Decode(byte[] bytes)
    {
        Check(bytes.Length > 0 && bytes.Length <= MaxBytes);
        var t = new Tokens(Utf8.GetString(bytes).TrimStart('\uFEFF'));
        Check(t.Word() == "TCE_SESSION");
        int version = t.Int(); Check(version is >= 1 and <= 4);
        int order = version >= 3 ? t.Int() : 0;
        Check(order >= 0 && order <= (version == 3 ? 2 : version == 4 ? 4 : 0));
        string destination = t.Quoted();
        int selected = t.Int(); long playhead = t.Long(); bool mute = t.Bool();
        int encoder = t.Int(), workers = t.Int(), quality = t.Int(); bool completed = t.Bool();
        string custom = t.Quoted(), report = t.Quoted();
        long reviewMs = 0, renderMs = 0; ulong outputBytes = 0; bool known = false;
        if (version >= 2) { reviewMs = t.Long(); renderMs = t.Long(); outputBytes = t.ULong(); known = t.Bool(); }
        int count = t.Int(); Check(count is > 0 and <= ReviewQueue.Maximum);
        var entries = new SessionRecording[count];
        for (int i = 0; i < count; i++)
        {
            string path = t.Quoted();
            var fingerprint = new SourceFingerprint(t.Long(), t.Long());
            long length = t.Long(), buffer = t.Long(), arrival = t.Long(), departure = t.Long();
            int active = t.Int(); long pending = t.Long(); int state = t.Int(); bool touched = t.Bool(); int gaps = t.Int();
            Check(buffer >= 0 && buffer <= 5000 && buffer % 1000 == 0 &&
                arrival >= -1 && departure >= -1 && pending >= -1 && state is >= 0 and <= 2 && gaps is >= 0 and <= 1000);
            var intervals = ImmutableArray.CreateBuilder<EditInterval>(gaps);
            for (int g = 0; g < gaps; g++) intervals.Add(new(t.Long(), t.Long()));
            entries[i] = new(path, fingerprint, new EditPlan
            {
                Length = length, BufferSeconds = (int)(buffer / 1000),
                Arrival = arrival < 0 ? null : arrival, Departure = departure < 0 ? null : departure,
                PendingGap = pending < 0 ? null : pending, ActiveGap = active,
                Decision = (ReviewDecision)state, Touched = touched, Gaps = intervals.MoveToImmutable()
            });
        }
        Check(t.Word() == "END" && t.End());
        var session = new EditorSession(version, (QueueOrder)order, destination, selected, playhead, mute, reviewMs, entries,
            new(encoder, workers, quality, custom, completed, report, renderMs, outputBytes, known));
        Validate(session);
        return session;
    }

    // C++ std::quoted uses backslash to escape both quote and backslash.
    // Quoted text may contain line breaks (legacy render reports).
    private sealed class Tokens(string text)
    {
        private int i;
        private void Whitespace() { while (i < text.Length && char.IsWhiteSpace(text[i])) i++; }
        public bool End() { Whitespace(); return i == text.Length; }
        public string Word()
        {
            Whitespace(); int start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
            Check(i > start && i - start <= 64);
            return text[start..i];
        }
        public string Quoted()
        {
            Whitespace(); Check(i < text.Length && text[i++] == '"');
            var b = new StringBuilder();
            while (i < text.Length)
            {
                char c = text[i++];
                if (c == '"') return b.ToString();
                if (c == '\\') { Check(i < text.Length); c = text[i++]; }
                b.Append(c); Check(b.Length < 65536);
            }
            throw new InvalidDataException("Unterminated quoted session field.");
        }
        public long Long() { Check(long.TryParse(Word(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)); return n; }
        public ulong ULong() { Check(ulong.TryParse(Word(), NumberStyles.None, CultureInfo.InvariantCulture, out var n)); return n; }
        public int Int() { long n = Long(); Check(n is >= int.MinValue and <= int.MaxValue); return (int)n; }
        public bool Bool() { int n = Int(); Check(n is 0 or 1); return n == 1; }
    }
}

public static class EditorSessionFile
{
    // A backup lives beside the session in Backups, not in the main listing.
    // Existing backups are never moved or overwritten.
    public static string BackupPath(string sessionPath, int? previousFormat)
    {
        string reason = previousFormat is int version ? "v" + version.ToString(CultureInfo.InvariantCulture) : "previous";
        return Path.Combine(Path.GetDirectoryName(sessionPath)!, "Backups",
            Path.GetFileNameWithoutExtension(sessionPath) + "-backup-" + reason + "-" + Guid.NewGuid().ToString("N")[..8] + ".tce");
    }

    public static (EditorSession Session, SourceFingerprint Fingerprint) Read(string path)
    {
        var before = SourceFingerprint.Read(path) ?? throw new IOException("Session file is unavailable.");
        if (before.Bytes is <= 0 or > EditorSessionCodec.MaxBytes) throw new InvalidDataException("Invalid session size.");
        byte[] data;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            data = new byte[(int)before.Bytes]; stream.ReadExactly(data);
            if (stream.ReadByte() != -1) throw new IOException("Session changed during read.");
        }
        if (!before.Matches(path)) throw new IOException("Session changed during read.");
        return (EditorSessionCodec.Decode(data), before);
    }
    // An exclusive temp file in the destination directory, flushed before
    // atomic publication. Expected identity protects externally changed files.
    public static SourceFingerprint Write(string path, byte[] bytes, SourceFingerprint? expected, string? backup = null)
    {
        if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".tce", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose an absolute .tce filename.");
        if (bytes.Length is <= 0 or > EditorSessionCodec.MaxBytes) throw new InvalidDataException("Invalid session size.");
        string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            if (SourceFingerprint.Read(path) != expected)
                throw new IOException("Session file changed or disappeared. Use Save As.");
            if (expected is not null)
            {
                if (backup is not null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    if (File.Exists(backup)) throw new IOException("Backup already exists.");
                }
                File.Replace(temp, path, backup);
            }
            else File.Move(temp, path, false);
            return SourceFingerprint.Read(path) ?? throw new IOException("Unable to verify saved session.");
        }
        finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
