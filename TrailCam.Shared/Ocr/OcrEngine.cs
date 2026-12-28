namespace TrailCam.Shared.Ocr;

public sealed class OcrEngine(OrganizerPreferences options)
{
    public static string[] FrameArguments(string video, string image, CropRegion crop) =>
        ["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-i", video,
            "-vf", crop.Filter(), "-frames:v", "1", image];

    public static string[] TesseractArguments(string image, string format = TimestampParser.DefaultFormat) =>
        [image, "stdout", "-l", "eng", "--psm", "7", "-c",
            format == TimestampParser.DefaultFormat ? "tessedit_char_whitelist=0123456789/: " :
            "tessedit_char_whitelist=0123456789/:.-_ TAPMapm"];
    public static string[] WithLocalTessdata(string executable, IEnumerable<string> arguments)
    {
        if(!Path.IsPathFullyQualified(executable))return arguments.ToArray();
        string data=Path.Combine(Path.GetDirectoryName(executable)!,"tessdata");
        return File.Exists(Path.Combine(data,"eng.traineddata"))
            ?arguments.Concat(new[]{"--tessdata-dir",data}).ToArray():arguments.ToArray();
    }
    public static string[] PreviewArguments(string video, string image) =>
        ["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-i", video, "-frames:v", "1", image];

    public async Task<string> TestDependenciesAsync(CancellationToken token, bool includeRecovery = false)
    {
        var versions = new List<string>();
        static string First(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "(version not reported)";
        if (TimestampSources.UsesMetadata(options.TimestampSource) || includeRecovery)
        {
            var probe = await ProcessRunner.CheckedAsync(options.ProbePath, ["-version"], token).ConfigureAwait(false);
            versions.Add(First(probe.Stdout));
        }
        if (TimestampSources.UsesOcr(options.TimestampSource) || includeRecovery)
        {
            var ff = await ProcessRunner.CheckedAsync(options.FFmpeg, ["-version"], token).ConfigureAwait(false);
            versions.Add(First(ff.Stdout));
        }
        if (TimestampSources.UsesOcr(options.TimestampSource))
        {
            var tess = await ProcessRunner.CheckedAsync(options.Tesseract, ["--version"], token).ConfigureAwait(false);
            var langs = await ProcessRunner.CheckedAsync(options.Tesseract, WithLocalTessdata(options.Tesseract, ["--list-langs"]), token).ConfigureAwait(false);
            if (!langs.Stdout.Split('\n').Any(s => s.TrimEnd('\r') == "eng"))
                throw new IOException("Tesseract English language data not found.");
            versions.Add(First(tess.Stdout)); versions.Add("eng available");
        }
        return versions.Count == 0 ? "Filesystem timestamp mode — no external tools required for ordinary files; supported AVI recovery checks FFmpeg/FFprobe on demand." : string.Join(" | ", versions);
    }

    private static bool IsAvi(string video) => Path.GetExtension(video).Equals(".avi", StringComparison.OrdinalIgnoreCase);
    private static string AviFailureDetail(string video, CancellationToken token) =>
        "AVI recovery not applied: " + AviRecovery.Describe(video, token);
    private static OcrResult MarkRecovered(OcrResult result) => result with {
        RecoveredAvi = true,
        ProposedName = result.Ok ? Path.ChangeExtension(result.ProposedName, ".mp4") : "",
        Note = ("AVI recovery verified; primary H.264 + PCM; copy as MP4. " + result.Note).Trim()
    };

    public async Task<OcrResult> ReadTimestampAsync(string video, CancellationToken token)
    {
        string? temp = null;
        try
        {
            string? recovered = null;
            if (IsAvi(video))
                recovered = await AviRecovery.RecoverIfSupportedAsync(video,
                    () => temp = Directory.CreateTempSubdirectory("TCO-avi-").FullName, options, token).ConfigureAwait(false);
            var result = await TimestampSources.ReadAsync(options.TimestampSource,
                (method, ct) => ReadSingleAsync(method == TimestampSource.OverlayOcr && recovered is not null ? recovered : video, method, ct), token).ConfigureAwait(false);
            if (recovered is not null) return MarkRecovered(result);
            if (!result.Ok && IsAvi(video) && (result.Error.Contains("Invalid sample rate", StringComparison.OrdinalIgnoreCase) ||
                result.Error.Contains("Error opening input", StringComparison.OrdinalIgnoreCase) ||
                result.Error.Contains("Invalid data found", StringComparison.OrdinalIgnoreCase)))
                return result with { Note = (result.Note + " " + AviFailureDetail(video, token)).Trim() };
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return OcrResult.Failed((IsAvi(video) ? "AVI recovery: " : "") + ex.Message); }
        finally { if (temp is not null) Cleanup(temp); }
    }

    public Task<OcrResult> ReadSingleAsync(string video, TimestampSource method, CancellationToken token) => method switch
    {
        TimestampSource.OverlayOcr => ReadOcrAsync(video, token),
        TimestampSource.EmbeddedCreationTime => MetadataTimestamp.ReadAsync(video, options, token),
        TimestampSource.Created or TimestampSource.Modified => Task.FromResult(TimestampSources.ReadFilesystem(video, method, token)),
        _ => Task.FromResult(OcrResult.Failed("Invalid timestamp source."))
    };

    private async Task<OcrResult> ReadOcrAsync(string video, CancellationToken token)
    {
        string? temp = null;
        try
        {
            token.ThrowIfCancellationRequested();
            // Unique private scratch directory for each OCR operation, as in 1.x.
            temp = Directory.CreateTempSubdirectory("TCO-").FullName;
            string image = Path.Combine(temp, "frame.png");
            await ProcessRunner.CheckedAsync(options.FFmpeg, FrameArguments(video, image, options.Crop), token).ConfigureAwait(false);
            if (!File.Exists(image)) return OcrResult.Failed("FFmpeg did not produce a frame.") with { Source = "OCR" };
            var text = await ProcessRunner.CheckedAsync(options.Tesseract, WithLocalTessdata(options.Tesseract,TesseractArguments(image, options.OcrFormat)), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return TimestampParser.Parse(text.Stdout, options.OcrFormat) with { Source = "OCR", Raw = text.Stdout.Trim() };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException
            or ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { return OcrResult.Failed(ex.Message) with { Source = "OCR" }; }
        finally
        {
            if (temp != null)
            {
                try { Directory.Delete(temp, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    public async Task<VideoFrame> LoadFrameAsync(string video, CancellationToken token)
    {
        string temp = Directory.CreateTempSubdirectory("TCO-preview-").FullName;
        try
        {
            string file = Path.Combine(temp, "frame.png");
            string? recovered = await AviRecovery.RecoverIfSupportedAsync(video, temp, options, token).ConfigureAwait(false);
            try
            {
                await ProcessRunner.CheckedAsync(options.FFmpeg, PreviewArguments(recovered ?? video, file), token).ConfigureAwait(false);
            }
            catch (IOException ex) when (recovered is null && IsAvi(video))
            {
                throw new IOException(AviFailureDetail(video, token) + Environment.NewLine + ex.Message, ex);
            }
            return new(await File.ReadAllBytesAsync(file, token).ConfigureAwait(false), recovered is not null);
        }
        finally { Cleanup(temp); }
    }

    public async Task<OcrPreview> PreviewAsync(string video, CancellationToken token)
    {
        string temp = Directory.CreateTempSubdirectory("TCO-preview-").FullName;
        try
        {
            string file = Path.Combine(temp, "crop.png");
            string? recovery = await AviRecovery.RecoverIfSupportedAsync(video, temp, options, token).ConfigureAwait(false);
            try
            {
                await ProcessRunner.CheckedAsync(options.FFmpeg, FrameArguments(recovery ?? video, file, options.Crop), token).ConfigureAwait(false);
            }
            catch (IOException ex) when (recovery is null && IsAvi(video))
            {
                throw new IOException(AviFailureDetail(video, token) + Environment.NewLine + ex.Message, ex);
            }
            byte[] image = await File.ReadAllBytesAsync(file, token).ConfigureAwait(false);
            try
            {
                var text = await ProcessRunner.CheckedAsync(options.Tesseract, WithLocalTessdata(options.Tesseract,TesseractArguments(file, options.OcrFormat)), token).ConfigureAwait(false);
                var result = TimestampParser.Parse(text.Stdout, options.OcrFormat) with { Source = "OCR", Raw = text.Stdout.Trim() };
                return new(image, text.Stdout.Trim(), recovery is null ? result : MarkRecovered(result));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return new(image, "", OcrResult.Failed(ex.Message) with { Source = "OCR" }); }
        }
        finally { Cleanup(temp); }
    }

    private static void Cleanup(string temp)
    {
        try { Directory.Delete(temp, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

public sealed record VideoFrame(byte[] Image, bool RecoveredAvi);

public sealed record OcrPreview(byte[] Image, string RawText, OcrResult Result);
