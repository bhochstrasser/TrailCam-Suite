namespace TrailCam.Shared.Editor;

// Metadata match, not a content hash. History snapshots are never modified.
public sealed class SourceHistory
{
    private readonly Dictionary<string,HashSet<SourceFingerprint>> entries=new(StringComparer.OrdinalIgnoreCase);
    public int Skipped { get; private set; }
    public bool Matches(string path,SourceFingerprint fingerprint)=>
        entries.TryGetValue(Path.GetFileName(path),out var set)&&set.Contains(fingerprint);

    public static SourceHistory Load(IEnumerable<string> dataRoots)
    {
        var result=new SourceHistory();
        foreach(var root in dataRoots.Distinct(ReviewQueue.Paths))
        foreach(var kind in new[]{"History","CompileHistory"})
        {
            string folder=Path.Combine(root,kind);
            try
            {
                if(!Directory.Exists(folder))continue;
                if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0){result.Skipped++;continue;}
                foreach(var file in Directory.EnumerateFiles(folder,"*.tce"))
                {
                    try
                    {
                        if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("History link.");
                        var session=EditorSessionFile.Read(file).Session;
                        if((kind=="History"&&!session.Render.Completed)||session.Recordings.Any(r=>r.Plan.Decision==ReviewDecision.Pending))
                            throw new InvalidDataException("Incomplete history snapshot.");
                        foreach(var row in session.Recordings)
                        {
                            string name=Path.GetFileName(row.Path);
                            if(!result.entries.TryGetValue(name,out var set))result.entries[name]=set=new();
                            set.Add(row.Fingerprint);
                        }
                    }
                    catch(Exception){result.Skipped++;}
                }
            }
            catch(Exception){result.Skipped++;}
        }
        return result;
    }
}
