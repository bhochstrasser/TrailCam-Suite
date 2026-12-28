namespace TrailCam.Shared;

// Copy only known application-owned data. Original folders and files remain intact.
public static class UserDataMigration
{
    public static string[] Sources(AppKind kind,string local)
    {
        string app=kind==AppKind.Editor?"TCE":"TCO";
        var candidates=new List<string>{Path.Combine(local,"TrailCamSuite","2.0-dev",app),
            Path.Combine(local,kind==AppKind.Editor?"TrailCamEditor":"TrailCamOrganizer")};
        return candidates.Where(d=>Directory.Exists(d)&&(File.GetAttributes(d)&FileAttributes.ReparsePoint)==0).ToArray();
    }

    public static void Copy(AppKind kind,SettingsStore destination,IReadOnlyList<string> sources,string baseDirectory)
    {
        string target=Path.GetDirectoryName(destination.PathName)!;
        if(Directory.Exists(target))throw new IOException("Production data already exists; migration will not overwrite it.");
        string stage=target+".migration-"+Guid.NewGuid().ToString("N");
        var staging=new SettingsStore(Path.Combine(stage,"settings.json"));
        Directory.CreateDirectory(stage);
        try
        {
            var settings=new AppSettings();
            foreach(var root in sources)
            {
                string oldSettings=Path.Combine(root,"settings.json");
                if(File.Exists(oldSettings))
                {
                    var loaded=new SettingsStore(oldSettings).Load();
                    if(loaded.Warning is not null)throw new IOException(loaded.Warning);
                    settings=loaded.Settings;break;
                }
            }
            string Replace(string? path,string? bundled,bool folder=false)
            {
                if(string.IsNullOrWhiteSpace(path))return "";
                if(path.Replace('/','\\').Contains(@"\TrailCam Suite 2.0 Beta\Tools\",StringComparison.OrdinalIgnoreCase))
                    return !string.IsNullOrWhiteSpace(bundled)?bundled:((folder?Directory.Exists(path):File.Exists(path))?path:"");
                return path;
            }
            var bundle=DependencyLocator.Bundled(kind,baseDirectory);
            if(kind==AppKind.Editor&&settings.Editor is {} e)
                settings=settings with {Editor=e with {FFmpeg=Replace(e.FFmpeg,bundle[0].Location),FFprobe=Replace(e.FFprobe,bundle[1].Location),VlcFolder=Replace(e.VlcFolder,bundle[2].Location,true)}};
            if(kind==AppKind.Organizer&&settings.Organizer is {} o)
                settings=settings with {Organizer=o with {FFmpeg=Replace(o.FFmpeg,bundle[0].Location),Tesseract=Replace(o.Tesseract,bundle[1].Location),FFprobe=Replace(o.FFprobe,DependencyLocator.ProbeFor(bundle[0].Location??"",""))}};
            staging.Save(settings);
            foreach(var root in sources)
                foreach(string sub in new[]{"CompileHistory","CompileLogs","ExportLogs","History","RenderLogs","Recovery"})
                {
                    // Recovery format can differ in 1.x. Copy only the 2.0 recovery snapshot,
                    // not locks, stale dev recovery variants or unrelated files.
                    if(sub=="Recovery"&&!root.Contains(Path.Combine("TrailCamSuite","2.0-dev"),StringComparison.OrdinalIgnoreCase))continue;
                    CopyTree(Path.Combine(root,sub),Path.Combine(stage,sub));
                }
            Directory.Move(stage,target);
        }
        catch
        {
            if(Directory.Exists(stage))Directory.Delete(stage,true);
            throw;
        }
    }

    private static void CopyTree(string source,string dest)
    {
        if(!Directory.Exists(source)||(File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)return;
        Directory.CreateDirectory(dest);
        foreach(string file in Directory.EnumerateFiles(source))
        {
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0||Path.GetExtension(file).Equals(".lock",StringComparison.OrdinalIgnoreCase))continue;
            string target=Path.Combine(dest,Path.GetFileName(file));
            // The first (2.0-dev) source takes precedence. Legacy originals are retained.
            if(!File.Exists(target))File.Copy(file,target,false);
        }
        foreach(string child in Directory.EnumerateDirectories(source))
            CopyTree(child,Path.Combine(dest,Path.GetFileName(child)));
    }
}
