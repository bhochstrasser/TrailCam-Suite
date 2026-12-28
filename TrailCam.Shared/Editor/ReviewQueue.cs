using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace TrailCam.Shared.Editor;

// Stable legacy ordering values are reserved for session compatibility.
public enum QueueOrder { Name = 0, Date = 1, Manual = 2, NameDown = 3, DateDown = 4 }
public sealed record QueueSnapshot(string[] Paths, QueueOrder Order, string? Active, string[] Selected);
public sealed record QueueEdit(string Action, QueueSnapshot Before, QueueSnapshot After,
    IReadOnlyDictionary<string, EditPlan> RemovedPlans) : HistoryEntry(Action);

public static class ReviewQueue
{
    public static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    public const int Maximum = 20000;
    public static string[] Sort(IEnumerable<string> paths, QueueOrder mode, Func<string, DateTime>? date = null)
    {
        if (mode == QueueOrder.Manual) return paths.ToArray();
        bool byDate = mode is QueueOrder.Date or QueueOrder.DateDown;
        if (byDate && date is null) throw new ArgumentNullException(nameof(date));
        var keys = paths.Select(p => (Path: p, Date: byDate ? date!(p) : DateTime.MinValue));
        var sorted = keys.OrderBy(p => p.Date).ThenBy(p => Path.GetFileName(p.Path), Paths).ThenBy(p => p.Path, Paths);
        return (mode is QueueOrder.NameDown or QueueOrder.DateDown ? sorted.Reverse() : sorted).Select(p => p.Path).ToArray();
    }
    public static string[] Move(string[] paths, IEnumerable<string> selection, bool down)
    {
        var selected = new HashSet<string>(selection, Paths);
        var result = paths.ToArray();
        for (int j = 1; j < result.Length; j++)
        {
            int i = down ? result.Length - 1 - j : j;
            int neighbor = down ? i + 1 : i - 1;
            if (selected.Contains(result[i]) && !selected.Contains(result[neighbor]))
                (result[i], result[neighbor]) = (result[neighbor], result[i]);
        }
        return result;
    }
    public static string[] Drop(string[] paths, IEnumerable<string> selection, int slot)
    {
        var selected = new HashSet<string>(selection, Paths);
        slot = Math.Clamp(slot, 0, paths.Length);
        return paths.Take(slot).Where(p => !selected.Contains(p))
            .Concat(paths.Where(selected.Contains)).Concat(paths.Skip(slot).Where(p => !selected.Contains(p))).ToArray();
    }

    // Read MP4 mvhd UTC creation time without launching a decoder or scanning mdat.
    // Bound every seek and support extended-length boxes as well as v0/v1 movie headers.
    public static DateTime? MovieCreationTime(Stream stream)
    {
        if (!stream.CanSeek) return null;
        long end = stream.Length, pos = 0;
        bool movie = false;
        Span<byte> header = stackalloc byte[16];
        var epoch = new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int count = 0; count < 4096 && end - pos >= 8; count++)
        {
            stream.Position = pos; stream.ReadExactly(header[..8]);
            ulong size = BinaryPrimitives.ReadUInt32BigEndian(header[..4]);
            uint kind = BinaryPrimitives.ReadUInt32BigEndian(header[4..8]);
            int bytes = 8;
            if (size == 1)
            {
                if (end - pos < 16) return null;
                stream.ReadExactly(header[..8]); size = BinaryPrimitives.ReadUInt64BigEndian(header[..8]); bytes = 16;
            }
            else if (size == 0) size = (ulong)(end - pos);
            if (size < (ulong)bytes || size > (ulong)(end - pos)) return null;
            if (!movie && kind == 0x6d6f6f76) // moov
            { movie = true; end = pos + (long)size; pos += bytes; continue; }
            if (movie && kind == 0x6d766864) // mvhd
            {
                if (size - (ulong)bytes < 8) return null;
                stream.ReadExactly(header[..8]);
                byte version = header[0];
                ulong seconds;
                if (version == 0) seconds = BinaryPrimitives.ReadUInt32BigEndian(header[4..8]);
                else if (version == 1 && size - (ulong)bytes >= 12)
                {
                    stream.ReadExactly(header[8..12]);
                    seconds = BinaryPrimitives.ReadUInt64BigEndian(header[4..12]);
                }
                else return null;
                if (seconds == 0 || seconds > (ulong)((DateTime.MaxValue.Ticks - epoch.Ticks) / TimeSpan.TicksPerSecond)) return null;
                return epoch.AddTicks((long)seconds * TimeSpan.TicksPerSecond);
            }
            pos += (long)size;
        }
        return null;
    }
    public static DateTime DateKey(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Recording is unavailable.", path);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return MovieCreationTime(stream) ?? info.LastWriteTimeUtc;
        }
        catch (EndOfStreamException) { return info.LastWriteTimeUtc; }
    }
}

public sealed record BatchStatistics(int Total, int Known, int Full, int Trimmed, int Split, int Excluded,
    int Segments, long Original, long ReviewedOriginal, long Kept)
{
    public int Approved => Full + Trimmed + Split;
    public int Reviewed => Approved + Excluded;
    public int Pending => Total - Reviewed;
    public long Omitted => ReviewedOriginal - Kept;
    public static BatchStatistics Calculate(IEnumerable<string> paths, IReadOnlyDictionary<string, EditPlan> plans)
    {
        int total = 0, known = 0, full = 0, trimmed = 0, split = 0, excluded = 0, segments = 0;
        long original = 0, reviewed = 0, kept = 0;
        foreach (var path in paths)
        {
            total++;
            if (!plans.TryGetValue(path, out var plan) || plan.Length <= 0) continue;
            known++; original += plan.Length;
            if (plan.Decision == ReviewDecision.Pending) continue;
            reviewed += plan.Length;
            switch (plan.Kind)
            {
                case ReviewKind.Full: full++; break;
                case ReviewKind.Trimmed: trimmed++; break;
                case ReviewKind.Split: split++; break;
                case ReviewKind.Excluded: excluded++; continue;
            }
            var retained = plan.Segments();
            segments += retained.Count; kept += retained.Sum(s => s.Length);
        }
        return new(total, known, full, trimmed, split, excluded, segments, original, reviewed, kept);
    }
    public static string Csv(IEnumerable<string> paths, IReadOnlyDictionary<string, EditPlan> plans, string outputFolder, IReadOnlyDictionary<string, long>? sizes = null, long reviewMs = 0)
    {
        var csv = new StringBuilder();
        void Row(params string[] fields) => csv.AppendLine(string.Join(",", fields.Select(f => "\"" + f.Replace("\"", "\"\"") + "\"")));
        string N(long n) => n.ToString(CultureInfo.InvariantCulture);
        Row("queue_order","source_path","source_bytes","duration_ms","decision","buffer_ms","approved_retained_ms","approved_omitted_ms","retained_intervals_ms","output_folder","batch_review_ms_approx");
        int index = 0;
        foreach (var path in paths)
        {
            plans.TryGetValue(path, out var plan);
            var kind = plan?.Kind ?? ReviewKind.Pending;
            bool pending = kind == ReviewKind.Pending;
            var intervals = plan?.Decision == ReviewDecision.Approved ? plan.Segments() : Array.Empty<EditInterval>();
            long keep = intervals.Sum(s => s.Length);
            Row(N(++index),path,sizes is not null && sizes.TryGetValue(path, out long bytes) ? N(bytes) : "",plan is { Length: > 0 } ? N(plan.Length) : "",kind.ToString(),
                plan is null ? "" : N(plan.BufferMilliseconds),pending ? "" : N(keep),
                pending || plan is null ? "" : N(plan.Length - keep),
                string.Join("; ",intervals.Select(s => N(s.Start)+"-"+N(s.End))),outputFolder,N(reviewMs));
        }
        return csv.ToString();
    }
}
