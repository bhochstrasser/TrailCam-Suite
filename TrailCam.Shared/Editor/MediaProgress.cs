using System.Globalization;
namespace TrailCam.Shared.Editor;

public static class MediaProgress
{
    public static long? OutputMicroseconds(string line) =>
        line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
        long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out long us)
        ? Math.Max(0, us) : null;
    public static string[] WithProgress(IEnumerable<string> arguments) =>
        new[] { "-progress", "pipe:1", "-nostats" }.Concat(arguments).ToArray();
    public static string[] Metadata(string output, string ffmpegVersion) =>
        ["-metadata", "title=" + Path.GetFileNameWithoutExtension(output),
         "-metadata", "comment=Created by TrailCam Editor " + BuildInfo.EditorVersion,
         "-metadata",  "encoding_tool=FFmpeg " + ffmpegVersion];
    public static string Version(string stdout)
    {
        var parts = stdout.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3 && parts[1] == "version" ? parts[2] : "(version unavailable)";
    }
}
