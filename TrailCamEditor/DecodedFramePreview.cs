using System.IO;
using System.Windows.Media.Imaging;
using TrailCam.Shared;
using TrailCam.Shared.Editor;

namespace TrailCamEditor;

// One short-lived stepping session. FFmpeg decodes from the beginning so
// selected frame ordinals match FFprobe even with sparse keyframes or VFR.
// Only a bounded neighborhood of images is retained; never alter the source.
internal sealed class DecodedFramePreview(string source, string ffmpeg, string ffprobe)
{
    private FrameTimestampIndex? index;
    private Dictionary<int, BitmapSource> cache = new();
    public async Task<DecodedFrame> StepAsync(long anchor, int? current, int direction, CancellationToken token)
    {
        if (index is null)
        {
            var result = await ProcessRunner.CheckedAsync(ffprobe,
                ["-v", "error", "-select_streams", "v:0", "-show_frames", "-show_format",
                 "-show_entries", "frame=best_effort_timestamp_time:format=start_time", "-of", "json", source],
                token).ConfigureAwait(false);
            index = FrameTimestampIndex.Parse(result.Stdout);
        }
        int target = index.Step(current ?? index.Nearest(anchor), direction);
        if (!cache.TryGetValue(target, out var image))
        {
            // Bias the next window toward the travel direction; overlap the
            // current frame so one direction change is generally cached.
            int first = Math.Max(0, target - (direction < 0 ? 8 : 2));
            int last = Math.Min(index.Count - 1, first + 11);
            await DecodeWindow(first, last, token).ConfigureAwait(false);
            image = cache[target];
        }
        token.ThrowIfCancellationRequested();
        return new(target, index.Position(target), index.Count, image);
    }

    private async Task DecodeWindow(int first, int last, CancellationToken token)
    {
        string directory = Path.Combine(Path.GetTempPath(), "TrailCamEditor-frames-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            // Use PNG, no FPS conversion, one image for each selected ordinal.
            // Scale down large recordings while retaining their encoded pixel dimensions
            // proportionally (the trail-camera test footage uses square pixels).
            string filter = FormattableString.Invariant($"select=between(n\\,{first}\\,{last}),scale='min(1440,iw)':-2");
            await ProcessRunner.CheckedAsync(ffmpeg,
                ["-hide_banner", "-loglevel", "error", "-nostdin", "-i", source, "-map", "0:v:0",
                 "-an", "-sn", "-dn", "-vf", filter, "-fps_mode", "passthrough",
                 "-frames:v", (last - first + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                 "-c:v", "png", "-threads", "2", "-start_number", "0", Path.Combine(directory, "frame-%03d.png")],
                token).ConfigureAwait(false);
            var next = new Dictionary<int, BitmapSource>();
            for (int i = first; i <= last; i++)
            {
                token.ThrowIfCancellationRequested();
                using var stream = File.OpenRead(Path.Combine(directory, FormattableString.Invariant($"frame-{i - first:000}.png")));
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                next.Add(i, bitmap);
            }
            cache = next;
        }
        finally
        {
            try { Directory.Delete(directory, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

internal sealed record DecodedFrame(int Index, long Position, int Count, BitmapSource Image);
