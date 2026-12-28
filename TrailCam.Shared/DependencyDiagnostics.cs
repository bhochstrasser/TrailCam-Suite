using System.Diagnostics;
using TrailCam.Shared.Editor;
using TrailCam.Shared.Ocr;
namespace TrailCam.Shared;

public sealed record ToolDiagnostic(string Path, string Detail, bool Ready);
public static class DependencyDiagnostics
{
    public static async Task<ToolDiagnostic> Executable(string path, bool tesseract, CancellationToken token)
    {
        try
        {
            var r=await ProcessRunner.RunAsync(path,tesseract?["--version"]:["-version"],token,TimeSpan.FromSeconds(12));
            if(r.ExitCode!=0) return new(path,$"Test failed (exit {r.ExitCode})",false);
            string first=(r.Stdout+"\n"+r.Stderr).Split('\n',StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim()??"";
            string version=tesseract?first:MediaProgress.Version(first);
            if(tesseract)
            {
                var langs=await ProcessRunner.RunAsync(path,OcrEngine.WithLocalTessdata(path,["--list-langs"]),token,TimeSpan.FromSeconds(12));
                bool eng=langs.ExitCode==0&&langs.Stdout.Split('\n').Any(s=>s.Trim()=="eng");
                return new(path,version+(eng?" · English available":" · English data missing"),eng&&!string.IsNullOrWhiteSpace(version));
            }
            return new(path,version,version!="(version unavailable)");
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex){return new(path,File.Exists(path)?"Test failed: "+ex.Message:"Not found",false);}
    }
    public static ToolDiagnostic Vlc(string folder)
    {
        try
        {
            string dll=System.IO.Path.Combine(folder,"libvlc.dll");
            if(!File.Exists(dll)||!File.Exists(System.IO.Path.Combine(folder,"libvlccore.dll"))||!Directory.Exists(System.IO.Path.Combine(folder,"plugins")))return new(folder,"VLC files not found",false);
            var version=FileVersionInfo.GetVersionInfo(dll);
            if(version.FileMajorPart==0&&File.Exists(System.IO.Path.Combine(folder,"vlc.exe")))version=FileVersionInfo.GetVersionInfo(System.IO.Path.Combine(folder,"vlc.exe"));
            return new(folder,version.FileMajorPart==3?$"{version.FileMajorPart}.{version.FileMinorPart}.{version.FileBuildPart} · files located":$"{version.FileVersion??"Version unavailable"} · playback checked on apply",version.FileMajorPart==3||version.FileMajorPart==0);
        }
        catch(Exception ex){return new(folder,"Test failed: "+ex.Message,false);}
    }
}
