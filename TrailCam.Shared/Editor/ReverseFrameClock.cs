namespace TrailCam.Shared.Editor;

// An explicitly requested paused seek position, kept fractional between
// reverse steps. Unlike the native forward estimate, a stale (larger) VLC
// clock must not be merged into this position while a reverse seek settles.
public sealed class ReverseFrameClock
{
    private double? target;
    public bool IsActive => target.HasValue;

    public void Anchor(long position, long duration) =>
        target = PlaybackMath.Clamp(position, duration);

    public long Position(long reported, long duration) =>
        target is double t ? PlaybackMath.Clamp((long)Math.Round(t), duration)
            : PlaybackMath.Clamp(reported, duration);

    public long Retreat(long reported, float fps, long duration)
    {
        if (!IsActive) Anchor(reported, duration);
        double validFps = float.IsFinite(fps) && fps is >= 1 and <= 240 ? fps : 30;
        target = Math.Clamp(target!.Value - 1000d / validFps, 0, Math.Max(0, duration - 1));
        return Position(reported, duration);
    }

    // A time report in the target neighborhood acknowledges a seek, not a
    // decoded/presented-frame PTS. Visual verification is still necessary.
    public bool IsNear(long reported, float fps, long duration)
    {
        if (!IsActive) return false;
        double validFps = float.IsFinite(fps) && fps is >= 1 and <= 240 ? fps : 30;
        return Math.Abs(reported - Position(reported, duration)) <= Math.Min(15, 500d / validFps);
    }

    public void Reset() => target = null;
}
