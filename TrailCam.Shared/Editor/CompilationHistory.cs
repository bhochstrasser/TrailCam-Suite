using System.Globalization;
using System.Text.Json;

namespace TrailCam.Shared.Editor;

public sealed record CompilationAttempt(string Directory,string Session,string Status,string Output,string Encoder,string Rate,string Decode,string Workers,string Elapsed,string Size,string Summary,string? Snapshot)
{
    public string Started { get; init; } = "";
    public bool NamedSession => Path.IsPathFullyQualified(Session) && Path.GetExtension(Session).Equals(".tce",StringComparison.OrdinalIgnoreCase);
    public string SessionName => NamedSession?Path.GetFileName(Session):"(untitled)";
    public int Attempts { get; init; } = 1;
    internal static string Fit(string value,int width)=>value.Length>width?value[..(width-1)]+"…":value.PadRight(width);
    private string ElapsedDisplay => Elapsed.Count(c=>c==':')==2&&TimeSpan.TryParse(Elapsed,CultureInfo.InvariantCulture,out var elapsed)
        ?elapsed.ToString(@"h\:mm\:ss\.fff",CultureInfo.InvariantCulture):Elapsed;
    private string SizeDisplay => Size.EndsWith(" GB",StringComparison.Ordinal)&&decimal.TryParse(Size[..^3],NumberStyles.Number,CultureInfo.InvariantCulture,out var size)
        ?size.ToString("0.000",CultureInfo.InvariantCulture)+" GB":Size;
    private string DecodeDisplay => Decode.StartsWith("CUDA",StringComparison.OrdinalIgnoreCase)?"CUDA":Decode;
    public static string Header => $"{Fit("Started",19)}   {Fit("Status",10)}   {Fit("Encoder",14)}   {Fit("Bitrate",9)}   {Fit("Decode",7)}   {Fit("Workers",7)}   {Fit("Elapsed",12)}   Size";
    public string Line => $"{Fit(Started,19)}   {Fit(Status,10)}   {Fit(Encoder,14)}   {Fit(Rate,9)}   {Fit(DecodeDisplay,7)}   {Fit(Workers,7)}   {Fit(ElapsedDisplay,12)}   {SizeDisplay}";
}

// One row per full session pathname; untitled/unlinked runs stay separate.
public sealed record CompilationSessionGroup(CompilationAttempt[] Rows)
{
    public CompilationAttempt Latest => Rows[0];
    public string Session => Latest.Session;
    public string SessionName => Latest.SessionName;
    public CompilationAttempt? LastSuccessful => Rows.FirstOrDefault(a=>a.Status=="SUCCESS");
    public int Successes => Rows.Count(a=>a.Status=="SUCCESS");
    public int Canceled => Rows.Count(a=>a.Status=="CANCELED");
    public int Failed => Rows.Count(a=>a.Status=="FAILED");
    public int Other => Rows.Length-Successes-Canceled-Failed;
    public static string Header => $"{CompilationAttempt.Fit("Session",30)}   {CompilationAttempt.Fit("Last attempt",19)}   {CompilationAttempt.Fit("Latest status",13)}   {"Attempts",8}   Last successful";
    public string Line => $"{CompilationAttempt.Fit(SessionName,30)}   {CompilationAttempt.Fit(Latest.Started,19)}   {CompilationAttempt.Fit(Latest.Status,13)}   {Rows.Length,8}   {LastSuccessful?.Started??"—"}";
}

public static class CompilationHistory
{
    public static CompilationSessionGroup[] Group(IEnumerable<CompilationAttempt> attempts)
    {
        var ordered=attempts.OrderByDescending(a=>a.Started,StringComparer.Ordinal)
            .ThenByDescending(a=>a.Directory,StringComparer.Ordinal).ToArray();
        return ordered.Where(a=>a.NamedSession).GroupBy(a=>a.Session,ReviewQueue.Paths)
            .Select(g=>new CompilationSessionGroup(g.ToArray()))
            .Concat(ordered.Where(a=>!a.NamedSession).Select(a=>new CompilationSessionGroup(new[]{a})))
            .OrderByDescending(g=>g.Latest.Started,StringComparer.Ordinal)
            .ThenByDescending(g=>g.Latest.Directory,StringComparer.Ordinal).ToArray();
    }

    private static string Read(string path)
    {
        if(!File.Exists(path))return "";
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 || new FileInfo(path).Length>1024*1024)
            throw new IOException("Unsafe or oversized history text.");
        return File.ReadAllText(path);
    }
    private static string Field(string text,string prefix)=>text.Replace("\r","").Split('\n')
        .FirstOrDefault(l=>l.StartsWith(prefix,StringComparison.Ordinal))?[prefix.Length..].Trim()??"";
    private static string First(params string[] values)=>values.FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v))??"";
    private static string TimeStamp(string dir,string settings)
    {
        var name=Path.GetFileName(dir);
        int offset=name.IndexOf("__",StringComparison.Ordinal);
        var stamp=First(Field(settings,"Started local: "),offset>=0?name[(offset+2)..]:name);
        return stamp.Length>=15&&DateTime.TryParseExact(stamp[..15],"yyyyMMdd-HHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt)
            ?dt.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture):"";
    }
    // Multiple roots are read-only. No copying or rewriting old reports.
    public static (CompilationAttempt[] Rows,int Skipped) Load(params string[] roots)
    {
        var rows=new List<CompilationAttempt>();int skipped=0;
        var seen=new HashSet<string>(ReviewQueue.Paths);
        foreach(string root in roots.Distinct(ReviewQueue.Paths))
        {
            try
            {
                if(!Directory.Exists(root))continue;
                if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                foreach(string dir in Directory.EnumerateDirectories(root))
                {
                    if(!seen.Add(Path.GetFullPath(dir)))continue;
                    try
                    {
                        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                        string summary=Read(Path.Combine(dir,"summary.txt")), settings=Read(Path.Combine(dir,"settings.txt"));
                        if(summary.Length==0&&settings.Length==0)continue;
                        string session=First(Read(Path.Combine(dir,"session.txt")).Trim(),Field(settings,"Session: "),Field(summary,"Session: "));
                        if(!Path.IsPathFullyQualified(session)||!Path.GetExtension(session).Equals(".tce",StringComparison.OrdinalIgnoreCase))session="(untitled)";
                        else session=Path.GetFullPath(session);
                        string status=First(Field(summary,"Status: "),"INCOMPLETE");
                        string output=First(Field(summary,"Output: "),Field(summary,"Requested output: "),settings.Split('\n')[0].TrimEnd('\r'));
                        string encoder="",rate="",decode="",workers="";
                        string[] lines=settings.Replace("\r","").Split('\n');
                        int firstLineEnd=settings.IndexOf('\n');
                        int start=firstLineEnd<0||!settings[(firstLineEnd+1)..].TrimStart().StartsWith('{')?-1:settings.IndexOf('{',firstLineEnd+1),end=settings.LastIndexOf('}');
                        if(start>=0&&end>start)
                        {
                            using var doc=JsonDocument.Parse(settings[start..(end+1)]);
                            var j=doc.RootElement;
                            string Get(string key)=>j.TryGetProperty(key,out var value)?value.ToString():"";
                            encoder=Get("Encoder");rate=Get("Mbps")+" Mbps";workers=Get("Workers");
                            decode=Get("CudaDecode").Equals("True",StringComparison.OrdinalIgnoreCase)&&Get("Nvenc").Equals("True",StringComparison.OrdinalIgnoreCase)?"CUDA":"CPU";
                        }
                        else if(lines.Length>1)
                        {
                            // v1.x settings: codec | bitrate Mbps | workers N | ...
                            var parts=lines[1].Split(" | ");
                            encoder=parts[0];rate=parts.Length>1?parts[1]:"";
                            workers=parts.FirstOrDefault(p=>p.StartsWith("workers ",StringComparison.Ordinal))?[8..]??"";
                            decode=Field(settings,"Decoder: ");
                        }
                        string? snapshot=Field(summary,"History snapshot: ");
                        if(string.IsNullOrWhiteSpace(snapshot))snapshot=null;
                        rows.Add(new(dir,session,status,output,encoder,rate,decode,workers,Field(summary,"Elapsed: "),Field(summary,"Output size: "),summary.Length==0?"No completed summary. Open the log folder for details.":summary,snapshot)
                        {Started=TimeStamp(dir,settings)});
                    }
                    catch(Exception){skipped++;}
                }
            }
            catch(Exception){skipped++;}
        }
        var counts=rows.Where(r=>r.NamedSession).GroupBy(r=>r.Session,ReviewQueue.Paths)
            .ToDictionary(g=>g.Key,g=>g.Count(),ReviewQueue.Paths);
        return (rows.Select(r=>r with {Attempts=r.NamedSession?counts[r.Session]:1})
            .OrderByDescending(r=>r.Started,StringComparer.Ordinal).ThenByDescending(r=>r.Directory,StringComparer.Ordinal).ToArray(),skipped);
    }
}
