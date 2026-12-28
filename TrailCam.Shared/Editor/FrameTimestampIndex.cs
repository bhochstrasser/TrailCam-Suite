using System.Globalization;
using System.Text.Json;

namespace TrailCam.Shared.Editor;

// FFprobe and FFmpeg use the same first video stream, in presentation order.
// Do not invent timestamps if a source cannot supply them.
public sealed class FrameTimestampIndex
{
    private readonly double[] milliseconds;
    private FrameTimestampIndex(double[] timestamps) => milliseconds = timestamps;
    public int Count => milliseconds.Length;
    public long Position(int index) => (long)Math.Round(milliseconds[index]);
    public int Step(int index, int direction) => Math.Clamp(index + Math.Sign(direction), 0, Count - 1);

    public int Nearest(long position)
    {
        int low = 0, high = Count;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (milliseconds[mid] < position) low = mid + 1; else high = mid;
        }
        if (low == 0) return 0;
        if (low == Count) return Count - 1;
        return position - milliseconds[low - 1] <= milliseconds[low] - position ? low - 1 : low;
    }

    public static FrameTimestampIndex Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var frames = root.GetProperty("frames");
        if (frames.GetArrayLength() is 0 or > 500_000)
            throw new InvalidDataException("Frame indexing requires 1–500,000 video frames.");
        static double Read(JsonElement value)
        {
            if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number) ||
                !double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
                !double.IsFinite(number))
                throw new InvalidDataException("Recording has missing or invalid frame timestamps.");
            return number;
        }
        double? start = null;
        if (root.TryGetProperty("format", out var format) && format.TryGetProperty("start_time", out var time) &&
            time.ToString() != "N/A") start = Read(time);
        var timestamps = new double[frames.GetArrayLength()];
        int i = 0;
        foreach (var frame in frames.EnumerateArray())
        {
            double timestamp = Read(frame.GetProperty("best_effort_timestamp_time"));
            start ??= timestamp;
            double ms = Math.Max(0, (timestamp - start.Value) * 1000);
            if (!double.IsFinite(ms) || ms > TimeSpan.MaxValue.TotalMilliseconds ||
                (i > 0 && ms < timestamps[i - 1]))
                throw new InvalidDataException("Recording frame timestamps are not in presentation order.");
            timestamps[i++] = ms;
        }
        return new FrameTimestampIndex(timestamps);
    }
}
