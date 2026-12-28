namespace TrailCam.Shared;

public sealed record DependencyStatus(string Name, string? Location)
{
    public bool Located => Location is not null;
    public string Status => Located ? "Located (not tested)" : "Not found";
}

// Discovery only. Never starts a process, installs a tool or changes PATH.
public static class DependencyLocator
{
    public static string ProbeFor(string ffmpeg,string fallback)
    {
        if(Path.IsPathFullyQualified(ffmpeg))
        {
            var sibling=Path.Combine(Path.GetDirectoryName(ffmpeg)!,"ffprobe.exe");
            if(File.Exists(sibling))return sibling;
        }
        return fallback;
    }
    public static string SharedTools(string baseDirectory) => Path.GetFullPath(Path.Combine(baseDirectory,"..","Tools"));
    public static IReadOnlyList<DependencyStatus> Bundled(AppKind app,string baseDirectory) =>
        Discover(app,baseDirectory,null,null);
    public static IReadOnlyList<DependencyStatus> Discover(AppKind app, string baseDirectory,
        string? path, string? programFiles)
    {
        string tools = Path.Combine(baseDirectory, "Tools");
        string siblingTools = SharedTools(baseDirectory);
        var pathDirs = (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim().Trim('"')).Where(Path.IsPathFullyQualified);
        IEnumerable<string> Candidates(string directory) =>
            new[] { Path.Combine(siblingTools, directory), Path.Combine(tools, directory) };
        string? Exe(string name, IEnumerable<string> dirs) =>
            dirs.Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
        string[] common = Candidates("FFmpeg").SelectMany(d=>new[]{d,Path.Combine(d,"bin")}).Concat(pathDirs).ToArray();
        var result = new List<DependencyStatus> { new("FFmpeg", Exe("ffmpeg.exe", common)) };
        if (app == AppKind.Organizer)
        {
            var tess = Candidates("Tesseract").ToList();
            if (!string.IsNullOrWhiteSpace(programFiles))
                tess.Add(Path.Combine(programFiles, "Tesseract-OCR"));
            result.Add(new("Tesseract OCR", Exe("tesseract.exe", tess.Concat(pathDirs))));
        }
        else
        {
            result.Add(new("FFprobe", Exe("ffprobe.exe", common)));
            var vlc = Candidates("VLC").ToList();
            if (!string.IsNullOrWhiteSpace(programFiles))
                vlc.Add(Path.Combine(programFiles, "VideoLAN", "VLC"));
            string? found = vlc.FirstOrDefault(d =>
                File.Exists(Path.Combine(d, "libvlc.dll")) &&
                File.Exists(Path.Combine(d, "libvlccore.dll")) &&
                Directory.Exists(Path.Combine(d, "plugins")));
            result.Add(new("LibVLC", found));
        }
        return result;
    }
}
