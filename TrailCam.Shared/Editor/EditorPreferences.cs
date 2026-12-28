namespace TrailCam.Shared.Editor;

public sealed record EditorPreferences
{
    public string VlcFolder { get; init; } = "";
    public string FFmpeg { get; init; } = "";
    public string FFprobe { get; init; } = "";
    public string SourceFolder { get; init; } = "";
    public string OutputFolder { get; init; } = "";
    public int BufferSeconds { get; init; } = 2;
    public bool Muted { get; init; }
    public string SessionFolder { get; init; } = "";
    public string[] RecentSessions { get; init; } = Array.Empty<string>();
    public double QueueWidth { get; init; } = 320;
    public CompileSettings? Compilation { get; init; }
}

public sealed class Recording(int number, string fullPath) : System.ComponentModel.INotifyPropertyChanged
{
    public int Number { get; } = number;
    public string FullPath { get; } = fullPath;
    public string Name => System.IO.Path.GetFileName(FullPath);
    private bool historical;
    public bool Historical
    {
        get => historical;
        set
        {
            if(historical==value)return;
            historical=value;
            PropertyChanged?.Invoke(this,new(nameof(DisplayName)));
            PropertyChanged?.Invoke(this,new(nameof(HistoryDescription)));
        }
    }
    public string DisplayName => Historical ? "[H] "+Name : Name;
    public string HistoryDescription => Historical ? "Previously compiled or exported (filename, size and last-write match)." : "";
    private ReviewKind review;
    public ReviewKind Review
    {
        get => review;
        set
        {
            if (review == value) return;
            review = value;
            PropertyChanged?.Invoke(this, new(nameof(Review)));
            PropertyChanged?.Invoke(this, new(nameof(ReviewMark)));
        }
    }
    public string ReviewMark => Review switch
    {
        ReviewKind.Full => "+", ReviewKind.Trimmed => "~", ReviewKind.Split => "~",
        ReviewKind.Excluded => "×", _ => "○"
    };
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public static IReadOnlyList<Recording> Build(IEnumerable<string> paths) =>
        paths.Where(p => string.Equals(Path.GetExtension(p), ".mp4", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select((p, i) => new Recording(i + 1, p)).ToArray();
}

public static class PlaybackMath
{
    public static long Clamp(long position, long duration) => Math.Clamp(position, 0, Math.Max(0, duration));
    public static long FrameMilliseconds(float fps) =>
        (long)Math.Max(1, Math.Round(1000.0 / (float.IsFinite(fps) && fps is >= 1 and <= 240 ? fps : 30)));
}

// Logical item offsets match the v1.x fixed-height recording queue.
public static class QueueMath
{
    public static int CenteredTop(int selected, int count, int visibleRows)
    {
        if (count <= 0 || selected < 0) return 0;
        int visible = Math.Clamp(visibleRows, 1, count);
        return Math.Clamp(Math.Min(selected, count - 1) - visible / 2, 0, count - visible);
    }
}

public static class ScrubMath
{
    // Avoid seeking at EOF itself, and leave a short decoding margin during live preview.
    public static long FinalTarget(long wanted, long duration) =>
        PlaybackMath.Clamp(wanted, Math.Max(0, duration - 1));
    public static long LiveTarget(long wanted, long duration) =>
        PlaybackMath.Clamp(wanted, Math.Max(0, duration - 250));
}
