namespace TrailCam.Shared.Editor;

// LibVLC 3 can display the next frame while its paused media clock remains
// unchanged. Maintain a bounded, fractional-millisecond estimate for native
// steps only. This is not a decoded-frame PTS or a guarantee of frame accuracy
// (e.g. variable-rate media, a dropped frame, or an imprecise seek anchor).
public sealed class FrameStepClock
{
    private double? estimate;
    public bool IsActive => estimate.HasValue;

    public long Observe(long reported, long duration)
    {
        if (!IsActive) return PlaybackMath.Clamp(reported, duration);
        // VLC may eventually publish a newer clock value. Never rewind the
        // estimate on a stale report; preserve sub-millisecond accumulation.
        double latest = PlaybackMath.Clamp(reported, duration);
        if (latest > estimate!.Value + 1) estimate = latest;
        estimate = Math.Clamp(estimate.Value, 0, Math.Max(0, duration));
        return PlaybackMath.Clamp((long)Math.Round(estimate.Value), duration);
    }

    public long Advance(long reportedBeforeStep, float fps, long duration)
    {
        if (!IsActive) estimate = PlaybackMath.Clamp(reportedBeforeStep, duration);
        else Observe(reportedBeforeStep, duration);
        double validFps = float.IsFinite(fps) && fps is >= 1 and <= 240 ? fps : 30;
        estimate = Math.Clamp(estimate!.Value + 1000d / validFps, 0, Math.Max(0, duration));
        return PlaybackMath.Clamp((long)Math.Round(estimate.Value), duration);
    }

    public void Reset() => estimate = null;
}
