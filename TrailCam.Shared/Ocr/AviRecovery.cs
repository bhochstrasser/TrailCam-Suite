using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace TrailCam.Shared.Ocr;

/// <summary>Independent recovery for the observed four-stream trail camera RIFF signature.
/// Extracts the primary Annex B H.264 and PCM payloads; never writes to the AVI.</summary>
public static class AviRecovery
{
    private sealed record Chunk(string Tag, long Data, long End);
    private sealed record Layout(long Start, long End, uint Frames, uint Rate, uint SampleRate, uint Channels, uint Width, uint Height);
    private static uint U32(byte[] b, int i) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i, 4));
    private static ushort U16(byte[] b, int i) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(i, 2));
    private static string Tag(byte[] b, int offset = 0, int length = 4) => Encoding.ASCII.GetString(b, offset, length);
    private static byte[] Read(Stream s, long at, int n)
    {
        s.Position = at;
        byte[] b = new byte[n]; s.ReadExactly(b); return b;
    }

    private static IEnumerable<Chunk> Chunks(Stream s, long start, long end, CancellationToken token)
    {
        for (long p = start; p < end;)
        {
            token.ThrowIfCancellationRequested();
            if (end - p < 8) throw new InvalidDataException("Incomplete AVI chunk header.");
            byte[] h = Read(s, p, 8);
            long data = p + 8, stop = data + U32(h, 4);
            long next = stop + ((stop - data) & 1);
            if (next > end) throw new InvalidDataException("AVI chunk exceeds its enclosing list.");
            yield return new(Tag(h), data, stop);
            p = next;
        }
    }

    private static (Layout? Layout, string Detail) Inspect(Stream s, CancellationToken token)
    {
        if (s.Length < 12) return (null, "File too short for RIFF header.");
        var riff = Read(s, 0, 12);
        if (Tag(riff) != "RIFF" || Tag(riff, 8) != "AVI ") return (null, "Not a single-RIFF AVI header.");
        long end = 8L + U32(riff, 4);
        // This initial implementation supports single-RIFF recordings only.
        if (end != s.Length) return (null, $"RIFF declared length {end}, actual length {s.Length}.");
        byte[]? main = null;
        var streams = new List<(byte[] Header, byte[] Format)>();
        Chunk? movi = null;
        bool headerSeen = false;
        foreach (var c in Chunks(s, 12, end, token))
        {
            if (c.Tag != "LIST" || c.End - c.Data < 4) continue;
            string kind = Tag(Read(s, c.Data, 4));
            if (kind == "movi") { if (movi is not null) return (null, "Multiple movi lists."); movi = c; continue; }
            if (kind != "hdrl") continue;
            if (headerSeen || c.End - c.Data > 1024 * 1024) return (null, "Duplicate or oversized hdrl list.");
            headerSeen = true;
            foreach (var child in Chunks(s, c.Data + 4, c.End, token))
            {
                if (child.Tag == "avih" && child.End - child.Data >= 56)
                    main = Read(s, child.Data, 56);
                if (child.Tag != "LIST" || child.End - child.Data < 4 || Tag(Read(s, child.Data, 4)) != "strl") continue;
                byte[]? h = null, f = null;
                foreach (var part in Chunks(s, child.Data + 4, child.End, token))
                {
                    if (part.Tag == "strh" && part.End - part.Data >= 56) h = Read(s, part.Data, 56);
                    if (part.Tag == "strf" && part.End - part.Data >= 16) f = Read(s, part.Data, 16);
                }
                if (h is null || f is null) return (null, $"Missing or short strh/strf in stream {streams.Count}.");
                if (streams.Count >= 4) return (null, "More than four stream descriptors.");
                streams.Add((h, f));
            }
        }
        if (main is null || movi is null) return (null, "Missing avih or movi.");
        if (streams.Count != 4 || U32(main, 24) != 3)
            return (null, $"Stream count: avih={U32(main, 24)}, descriptors={streams.Count} (expected 3 and 4).");
        var v = streams[0]; var a = streams[1]; var aux = streams[2]; var still = streams[3];
        if (Tag(v.Header, 0, 8) != "vidsH264" ||
            Tag(a.Header) != "auds" || Tag(aux.Header, 0, 8) != "vsdsH264" || Tag(still.Header, 0, 8) != "vsdsMJPG")
            return (null, "Stream types/handlers: " + string.Join(", ", streams.Select(x => Tag(x.Header, 0, 8).Replace("\0", "_"))));
        // Restrict to the observed camera family, using the real dimensions in avih.
        uint frames = U32(main, 16), width = U32(main, 32), height = U32(main, 36);
        uint rate = U32(v.Header, 24), scale = U32(v.Header, 20), sr = U32(a.Format, 4);
        uint channels = U16(a.Format, 2);
        if (frames == 0 || frames != U32(v.Header, 32) || width != 1920 || height != 1080 ||
            rate is not (25 or 30) || scale != 1 || U16(a.Format, 0) != 1 || channels != 1 || sr != 16000 ||
            U32(a.Format, 8) != sr * 2 || U16(a.Format, 12) != 2 || U16(a.Format, 14) != 16)
            return (null, $"Header differs from supported camera: frames avih={frames}, strh={U32(v.Header, 32)}; " +
                $"video={width}x{height}, rate/scale={rate}/{scale}; audio format={U16(a.Format, 0)}, " +
                $"channels={channels}, sample rate={sr}, byte rate={U32(a.Format, 8)}, block align={U16(a.Format, 12)}, bits={U16(a.Format, 14)}.");
        return (new Layout(movi.Data + 4, movi.End, frames, rate, sr, channels, width, height), "Supported camera signature.");
    }

    public static bool IsSupported(string path, CancellationToken token = default)
    {
        if (!Path.GetExtension(path).Equals(".avi", StringComparison.OrdinalIgnoreCase)) return false;
        using var s = File.OpenRead(path);
        try { return Inspect(s, token).Layout is not null; }
        catch (InvalidDataException) { return false; }
    }

    // Diagnostic only; does not relax recognition criteria or modify the source.
    public static string Describe(string path, CancellationToken token = default)
    {
        if (!Path.GetExtension(path).Equals(".avi", StringComparison.OrdinalIgnoreCase)) return "Not an AVI.";
        try
        {
            using var input = File.OpenRead(path);
            return Inspect(input, token).Detail;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        { return "Header inspection failed: " + ex.Message; }
    }

    public static Task<string?> RecoverIfSupportedAsync(string source, string scratch, OrganizerPreferences options, CancellationToken token) =>
        RecoverIfSupportedAsync(source, () => scratch, options, token);

    // Lazy scratch allocation: MP4 bypasses all AVI reads, normal AVI never creates recovery scratch.
    public static async Task<string?> RecoverIfSupportedAsync(string source, Func<string> makeScratch, OrganizerPreferences options, CancellationToken token)
    {
        if (!Path.GetExtension(source).Equals(".avi", StringComparison.OrdinalIgnoreCase)) return null;
        // Inspect before opening scratch outputs: ordinary AVIs follow the original path.
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        Layout? layout;
        try { layout = Inspect(input, token).Layout; }
        catch (InvalidDataException) { return null; }
        if (layout is null) return null;
        // Recovery tools are required only after positively identifying a supported file.
        string ffmpeg = options.FFmpeg, probePath = options.ProbePath;
        static bool Exists(string path) => Path.IsPathFullyQualified(path) && File.Exists(path);
        if (!Exists(ffmpeg)) throw new FileNotFoundException("Supported malformed AVI detected. Select FFmpeg in Settings for recovery.");
        if (!Exists(probePath)) throw new FileNotFoundException("Supported malformed AVI detected. Select FFprobe in Settings for recovery verification.");
        token.ThrowIfCancellationRequested();
        string scratch = makeScratch();
        string video = Path.Combine(scratch, "primary.h264"), audio = Path.Combine(scratch, "primary.pcm");
        string output = Path.Combine(scratch, "recovered.mp4");
        long videoChunks = 0, emptyVideoChunks = 0, samples = 0;
        byte[] buffer = new byte[128 * 1024];
        using (var v = new FileStream(video, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var a = new FileStream(audio, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            foreach (var c in Chunks(input, layout.Start, layout.End, token))
            {
                long size = c.End - c.Data;
                Stream? destination;
                if (c.Tag == "00dc")
                {
                    videoChunks++;
                    if (size == 0) { emptyVideoChunks++; continue; }
                    if (size < 4) throw new InvalidDataException("Empty or invalid primary H.264 chunk.");
                    var prefix = Read(input, c.Data, 4);
                    if (prefix[0] != 0 || prefix[1] != 0 || !(prefix[2] == 1 || (prefix[2] == 0 && prefix[3] == 1)))
                        throw new InvalidDataException("Primary video is not Annex B H.264.");
                    destination = v;
                }
                else if (c.Tag == "01wb")
                {
                    if (size == 0 || size % 2 != 0) throw new InvalidDataException("Invalid PCM chunk size.");
                    samples += size / 2; destination = a;
                }
                else if (c.Tag is "02wb" or "03wb" or "JUNK") continue;
                else throw new InvalidDataException("Unexpected AVI media chunk: " + c.Tag);
                input.Position = c.Data;
                while (size > 0)
                {
                    token.ThrowIfCancellationRequested();
                    int count = (int)Math.Min(buffer.Length, size);
                    input.ReadExactly(buffer.AsSpan(0, count));
                    await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    size -= count;
                }
            }
        }
        if (videoChunks != layout.Frames || samples == 0) throw new InvalidDataException("Primary streams incomplete.");
        string N(uint n) => n.ToString(CultureInfo.InvariantCulture);
        await ProcessRunner.CheckedAsync(ffmpeg, ["-hide_banner", "-v", "error", "-nostdin", "-xerror", "-n",
            "-f", "h264", "-framerate", N(layout.Rate), "-i", video,
            "-f", "s16le", "-ar", N(layout.SampleRate), "-ac", N(layout.Channels), "-i", audio,
            "-map", "0:v:0", "-map", "1:a:0", "-c", "copy", "-movflags", "+faststart", "-f", "mp4", output], token).ConfigureAwait(false);
        var probe = await ProcessRunner.CheckedAsync(probePath, ["-v", "error", "-show_streams", "-of", "json", output], token).ConfigureAwait(false);
        using var json = JsonDocument.Parse(probe.Stdout);
        var streams = json.RootElement.GetProperty("streams");
        if (streams.GetArrayLength() != 2) throw new InvalidDataException("Recovered MP4 must contain two streams.");
        var vs = streams[0]; var au = streams[1];
        if (vs.GetProperty("codec_name").GetString() != "h264" ||
            vs.GetProperty("width").GetUInt32() != layout.Width || vs.GetProperty("height").GetUInt32() != layout.Height ||
            vs.GetProperty("r_frame_rate").GetString() != N(layout.Rate) + "/1" ||
            au.GetProperty("codec_name").GetString() != "pcm_s16le" ||
            au.GetProperty("sample_rate").GetString() != N(layout.SampleRate) ||
            au.GetProperty("channels").GetUInt32() != layout.Channels ||
            !long.TryParse(au.GetProperty("nb_frames").GetString(), out long audioSamples) || audioSamples != samples ||
            !long.TryParse(vs.GetProperty("nb_frames").GetString(), out long actualFrames) ||
            actualFrames <= 0 || actualFrames != videoChunks - emptyVideoChunks)
            throw new InvalidDataException("Recovered stream verification failed.");
        token.ThrowIfCancellationRequested();
        return output;
    }
}
