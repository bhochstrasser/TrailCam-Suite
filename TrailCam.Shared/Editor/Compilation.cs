using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace TrailCam.Shared.Editor;

public enum CompileCodec { H264, Hevc, Av1 }
public sealed record CompileSettings
{
    public CompileCodec Codec { get; init; } = CompileCodec.Av1;
    public bool Nvenc { get; init; } = true;
    public bool CudaDecode { get; init; }
    public int Preset { get; init; } = 5;
    public int Workers { get; init; } = 4;
    public decimal H264Mbps { get; init; } = 6;
    public decimal HevcMbps { get; init; } = 4;
    public decimal Av1Mbps { get; init; } = 3;
    public int Channels { get; init; } = 1;
    public int FadeMs { get; init; } = 1000;
    public bool OpeningFade { get; init; } = true;
    public bool ClosingFade { get; init; } = true;
    public bool DateFades { get; init; } = true;
    public bool AudioFades { get; init; } = true;
    public bool VerifyDecode { get; init; }
    public bool VerifyCuda { get; init; } = true;
    public string Directory { get; init; } = "";
    public decimal Mbps => Codec switch { CompileCodec.H264 => H264Mbps, CompileCodec.Hevc => HevcMbps, _ => Av1Mbps };
    public static decimal MaxMbps(CompileCodec codec) => codec == CompileCodec.Hevc ? 15 : 40;
    public CompileSettings WithRate(CompileCodec codec, decimal rate) => codec switch
    {
        CompileCodec.H264 => this with { H264Mbps = rate },
        CompileCodec.Hevc => this with { HevcMbps = rate },
        _ => this with { Av1Mbps = rate }
    };
    public CompileSettings Normalized()
    {
        static decimal Rate(decimal value, decimal max, decimal fallback) => value >= .1m && value <= max ? decimal.Round(value,3) : fallback;
        return this with
        {
            Codec = Enum.IsDefined(Codec) ? Codec : CompileCodec.Av1,
            Workers = Math.Clamp(Workers, 1, 8), Preset = Preset == 7 ? 7 : 5, Channels = Channels == 2 ? 2 : 1,
            FadeMs = new[]{500,1000,1500,2000,3000,5000}.Contains(FadeMs) ? FadeMs : 1000,
            H264Mbps = Rate(H264Mbps,40,6), HevcMbps = Rate(HevcMbps,15,4), Av1Mbps = Rate(Av1Mbps,40,3),
            Directory = Directory ?? ""
        };
    }
    public string Encoder => Nvenc ? Codec switch
    { CompileCodec.H264 => "h264_nvenc", CompileCodec.Hevc => "hevc_nvenc", _ => "av1_nvenc" }
        : Codec switch { CompileCodec.H264 => "libx264", CompileCodec.Hevc => "libx265", _ => "libaom-av1" };
    public string CodecName => Codec switch { CompileCodec.H264 => "h264", CompileCodec.Hevc => "hevc", _ => "av1" };
    public string Tag => Codec switch { CompileCodec.H264 => "avc1", CompileCodec.Hevc => "hvc1", _ => "av01" };
    public string Layout => Channels == 2 ? "stereo" : "mono";
}

public sealed record CompileSegment(string Source, SourceFingerprint Fingerprint, EditPlan Plan,
    long Start, long End, DateTime? Date, bool FadeIn = false, bool FadeOut = false,
    bool HasAudio = false, bool CudaEligible = false, long Frames = 0, long Samples = 0, long DurationUs = 0);
public sealed record CompilePlan(EditorSession Session, CompileSegment[] Segments, int Excluded, bool DateEligible, string DateNote)
{
    public long TotalFrames => Segments.Sum(s => s.Frames);
    public static long FrameCount(long ms) => Math.Max(1,(ms*30+500)/1001);
    public static long FrameUs(long frames) => (frames*100100+1)/3;
    public static long FrameSamples(long frames) => (frames*8008+2)/5;
    public static DateTime? FilenameDate(string path) =>
        DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) ? date.Date : null;
    public static CompileSegment[] TimeAndFade(IEnumerable<CompileSegment> source, CompileSettings options, bool dateEligible)
    {
        var jobs=source.ToArray();
        long frames=0;
        for(int i=0;i<jobs.Length;i++)
        {
            var j=jobs[i]; long count=FrameCount(j.End-j.Start);
            jobs[i]=j with
            {
                Frames=count, Samples=FrameSamples(frames+count)-FrameSamples(frames),
                DurationUs=FrameUs(frames+count)-FrameUs(frames),
                FadeIn=i==0 ? options.OpeningFade : dateEligible && options.DateFades && j.Date!=jobs[i-1].Date,
                FadeOut=i==jobs.Length-1 ? options.ClosingFade : dateEligible && options.DateFades && j.Date!=jobs[i+1].Date
            };
            frames+=count;
        }
        return jobs;
    }
    public static CompilePlan Build(EditorSession session, CompileSettings options, Func<string,DateTime>? calendarKey=null)
    {
        if (session.Recordings.Length==0) throw new InvalidOperationException("Select recordings first.");
        var seen=new HashSet<string>(ReviewQueue.Paths); var jobs=new List<CompileSegment>(); int excluded=0;
        bool byDate=session.Order is QueueOrder.Date or QueueOrder.DateDown;
        bool eligible=session.Order!=QueueOrder.Manual;
        foreach(var r in session.Recordings)
        {
            if(!seen.Add(r.Path)) throw new InvalidDataException("Duplicate source: "+r.Path);
            var p=r.Plan;
            if(p.Decision==ReviewDecision.Excluded) { excluded++; continue; }
            if(p.Decision!=ReviewDecision.Approved || p.PendingGap.HasValue || p.Length<=0)
                throw new InvalidOperationException("Review every recording and finish pending gaps before compiling.");
            DateTime? date=session.Order==QueueOrder.Manual ? null : byDate
                ? (calendarKey is null ? ReviewQueue.DateKey(r.Path) : calendarKey(r.Path)).ToLocalTime().Date : FilenameDate(r.Path);
            if(date is null) eligible=false;
            var retained=p.Segments();
            if(retained.Count==0) throw new InvalidDataException("Empty approved plan: "+r.Path);
            foreach(var s in retained)
            {
                if(s.Start<0||s.End<=s.Start||s.End>p.Length) throw new InvalidDataException("Invalid retained interval.");
                jobs.Add(new(r.Path,r.Fingerprint,p,s.Start,s.End,date));
                if(jobs.Count>100000) throw new InvalidDataException("Compilation is limited to 100,000 segments.");
            }
        }
        if(jobs.Count==0) throw new InvalidOperationException("No approved footage to compile.");
        string note=session.Order==QueueOrder.Manual ? "Date fades unavailable in Manual order."
            : !eligible ? "Date fades require matching timestamped filenames in filename order."
            : byDate ? "Date fades use local calendar dates (MP4 creation time, file modification fallback)."
            : "Date fades use dates in approved recording filenames.";
        return new(session,TimeAndFade(jobs,options,eligible),excluded,eligible,note);
    }
}

public sealed record CompileProgress(int Phase, int Done, int Total, string Detail, double Fraction = -1, double Speed = 0);
public sealed record CompileResult(bool Success, bool Canceled, string Output, string Logs, string Report, long ElapsedMs);

public static class DirectCompiler
{
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    private static string N(long n)=>n.ToString(Inv);
    private static string Seconds(long ms)=>(ms/1000m).ToString("0.000",Inv);
    private static string Microseconds(long us)=>(us/1000000m).ToString("0.000000",Inv);
    public static string StageName(int i,CompileCodec codec)=>(i+1).ToString("D6",Inv)+(codec==CompileCodec.Av1?".mp4":".mov");
    public static string[] EncodeArguments(CompileSettings o, CompileSegment j,string target,bool cuda)
    {
        long f=Math.Min((o.FadeMs*30L+500)/1001,(j.Frames-1)/2);
        string vf="setpts=PTS-STARTPTS,fps=30000/1001:round=near,scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=1920:1080:(ow-iw)/2:(oh-ih)/2:black,setsar=1,format=yuv420p,tpad=stop_mode=clone:stop_duration=1,trim=end_frame="+N(j.Frames)+",setpts=PTS-STARTPTS";
        if(cuda) vf="hwdownload,format=nv12,format=yuv420p,"+vf;
        if(f>0&&j.FadeIn) vf+=",fade=t=in:s=0:n="+N(f);
        if(f>0&&j.FadeOut) vf+=",fade=t=out:s="+N(j.Frames-1-f)+":n="+N(f);
        string af="aresample=48000:async=1:first_pts=0,aformat=channel_layouts="+o.Layout+",apad,atrim=end_sample="+N(j.Samples)+",asetpts=PTS-STARTPTS";
        long a=Math.Min(CompilePlan.FrameSamples(f),j.Samples/2);
        if(o.AudioFades&&a>0&&j.FadeIn) af+=",afade=t=in:ss=0:ns="+N(a);
        if(o.AudioFades&&a>0&&j.FadeOut) af+=",afade=t=out:ss="+N(j.Samples-a)+":ns="+N(a);
        var args=new List<string>{"-hide_banner","-loglevel","warning","-nostdin","-n","-ss",Seconds(j.Start),"-accurate_seek"};
        if(cuda) args.AddRange(new[]{"-hwaccel","cuda","-hwaccel_output_format","cuda"});
        args.AddRange(new[]{"-i",j.Source});
        if(!j.HasAudio) args.AddRange(new[]{"-f","lavfi","-i","anullsrc=r=48000:cl="+o.Layout});
        long rate=(long)(o.Mbps*1000000m);
        args.AddRange(new[]{"-map","0:v:0","-map",j.HasAudio?"0:a:0":"1:a:0","-filter_threads","2","-vf",vf,"-af",af,"-c:v",o.Encoder});
        if(o.Nvenc) args.AddRange(new[]{"-preset","p"+N(o.Preset),"-rc","vbr"});
        else if(o.Codec==CompileCodec.Av1) args.AddRange(new[]{"-cpu-used","6","-row-mt","1","-lag-in-frames","0","-threads","4"});
        else
        {
            args.AddRange(new[]{"-preset","fast","-threads","4"});
            if(o.Codec==CompileCodec.Hevc) args.AddRange(new[]{"-x265-params","pools=2:frame-threads=1:bframes=0"});
        }
        args.AddRange(new[]{"-b:v",N(rate),"-maxrate",N((rate*4+1)/3),"-bufsize",N(rate*2)});
        if(o.Codec!=CompileCodec.Av1) args.AddRange(new[]{"-profile:v",o.Codec==CompileCodec.Hevc?"main":"high","-level:v","4.1"});
        args.AddRange(new[]{"-pix_fmt","yuv420p","-g","60","-bf","0","-r","30000/1001","-fps_mode","cfr","-video_track_timescale","30000","-c:a","pcm_s16le","-ar","48000","-ac",N(o.Channels),"-map_metadata","-1","-map_chapters","-1","-tag:v",o.Tag,target});
        return args.ToArray();
    }
    public static string[] JoinArguments(CompileSettings o,string manifest,string target,string? outputName=null,string ffmpegVersion="(version unavailable)")=>new[]{
        "-hide_banner","-loglevel","warning","-nostdin","-n","-f","concat","-safe","1","-i",manifest,
        "-map","0:v:0","-map","0:a:0","-c:v","copy","-c:a","aac","-b:a","192k","-ar","48000","-ac",N(o.Channels),
        "-video_track_timescale","30000","-tag:v",o.Tag,"-movflags","+faststart"}.Concat(MediaProgress.Metadata(outputName??target,ffmpegVersion)).Append(target).ToArray();
    public static string[] VerifyArguments(string final,bool cuda)=>MediaProgress.WithProgress(new[]{"-hide_banner","-v","error","-nostdin","-xerror"}.Concat(cuda?new[]{"-hwaccel","cuda","-hwaccel_output_format","cuda"}:Array.Empty<string>()).Concat(new[]{"-i",final,"-map","0:v:0","-map","0:a:0","-f","null","-"}));
    public static string Manifest(CompileSegment[] jobs,CompileCodec codec)=>"ffconcat version 1.0\n"+
        string.Concat(jobs.Select((j,i)=>"file '"+StageName(i,codec)+"'\nduration "+Microseconds(j.DurationUs)+"\n"));

    private sealed record Media(JsonElement Video,JsonElement? Audio,double Container,int VideoCount,int AudioCount);
    private static string Field(JsonElement e,string name)=>e.TryGetProperty(name,out var v)?v.ToString():"";
    private static long Int(JsonElement e,string name)=>long.TryParse(Field(e,name),NumberStyles.Integer,Inv,out var n)?n:-1;
    private static double Num(JsonElement e,string name)=>double.TryParse(Field(e,name),NumberStyles.Float,Inv,out var n)&&double.IsFinite(n)?n:double.NaN;
    private static Media ParseProbe(string text)
    {
        using var doc=JsonDocument.Parse(text);
        var root=doc.RootElement;
        var v=root.GetProperty("streams").EnumerateArray().Where(e=>Field(e,"codec_type")=="video").Select(e=>e.Clone()).ToArray();
        var a=root.GetProperty("streams").EnumerateArray().Where(e=>Field(e,"codec_type")=="audio").Select(e=>e.Clone()).ToArray();
        if(v.Length!=1) throw new InvalidDataException("Expected exactly one video stream.");
        return new(v[0],a.Length==0?null:a[0],Num(root.GetProperty("format"),"duration"),v.Length,a.Length);
    }
    private static void VerifyMedia(Media m,CompileSettings o,long frames,long samples,bool final)
    {
        var v=m.Video;
        if(m.AudioCount!=1 || m.Audio is not JsonElement a || Field(v,"codec_name")!=o.CodecName ||
            Field(v,"codec_tag_string")!=o.Tag||Field(v,"pix_fmt")!="yuv420p"||Int(v,"width")!=1920||Int(v,"height")!=1080||
            Int(v,"nb_frames")!=frames||Field(v,"time_base")!="1/30000"||Int(v,"duration_ts")!=frames*1001||
            (!final&&Field(v,"avg_frame_rate")!="30000/1001"))
            throw new InvalidDataException("Video format/frame verification failed.");
        if(Field(a,"codec_name")!=(final?"aac":"pcm_s16le")||Int(a,"sample_rate")!=48000||Int(a,"channels")!=o.Channels)
            throw new InvalidDataException("Audio format verification failed.");
        if(final ? !(Math.Abs(Num(a,"duration")-frames*1001d/30000)<=.1) :
            Field(a,"time_base")!="1/48000"||Int(a,"duration_ts")!=samples)
            throw new InvalidDataException("Audio duration/sample verification failed.");
    }
    public static CompileSegment ConstrainTail(CompileSegment j,double video,double container,double startTime,out string? note)
    {
        note=null;
        const double tolerance=.250001;
        double plan=j.Plan.Length/1000d;
        if(!(video>0)||!(Math.Abs(video-plan)<=tolerance || Math.Abs(container-plan)<=tolerance))
            throw new InvalidDataException("Source video/container duration differs from reviewed plan: "+j.Source);
        if(j.Start/1000d>=video) throw new InvalidDataException("Retained interval starts beyond video: "+j.Source);
        if(j.End/1000d-video>tolerance)
        {
            long limit=(long)Math.Floor(video*1000+1e-7);
            long lastMarker=new[]{j.Plan.Arrival??-1,j.Plan.Departure??-1,j.Plan.PendingGap??-1}
                .Concat(j.Plan.Gaps.SelectMany(g=>new[]{g.Start,g.End})).Max();
            if(!(Math.Abs(startTime)<=.000001&&container-video>tolerance&&Math.Abs(container-plan)<=tolerance&&lastMarker<=limit&&j.Start<limit))
                throw new InvalidDataException("Retained endpoint exceeds available video by more than 250 ms; review the recording: "+j.Source);
            note=$"Non-video tail omitted: {j.Source} | end {j.End} → {limit} ms";
            return j with { End=limit };
        }
        if(j.End/1000d>video) note=$"Short final-frame padding: {j.Source} | {j.End/1000d-video:0.000} s";
        return j;
    }
    public static void ValidateDestination(string output)
    {
        if(!Path.IsPathFullyQualified(output)||!string.Equals(Path.GetExtension(output),".mp4",StringComparison.OrdinalIgnoreCase)||
            !Directory.Exists(Path.GetDirectoryName(output))) throw new IOException("Choose an MP4 in an existing output folder.");
        if(File.Exists(output)||Directory.Exists(output)) throw new IOException("Output already exists. Choose a new filename; nothing is overwritten.");
    }
    private static void CheckSources(EditorSession s)
    {
        foreach(var r in s.Recordings) if(!r.Fingerprint.Matches(r.Path)) throw new IOException("Source changed or is missing: "+r.Path);
    }
    private static async Task<ProcessResult> Run(string exe,IEnumerable<string> args,string log,CancellationToken token,TimeSpan timeout,Action<string>? stdoutLine=null)
    {
        string[] a=args.ToArray();
        await File.WriteAllTextAsync(log+".args.json",JsonSerializer.Serialize(a,new JsonSerializerOptions{WriteIndented=true}),token).ConfigureAwait(false);
        var r=await ProcessRunner.RunAsync(exe,a,token,timeout,stdoutLine).ConfigureAwait(false);
        await File.WriteAllTextAsync(log,$"Exit code: {r.ExitCode}\n{r.Stdout}\n{r.Stderr}",CancellationToken.None).ConfigureAwait(false);
        return r;
    }
    private static void Success(ProcessResult r,string step)
    { if(r.ExitCode!=0) throw new IOException(step+" failed (exit "+r.ExitCode+"). "+r.Stderr.Trim()[..Math.Min(1200,r.Stderr.Trim().Length)]); }
    private static async Task<Media> Probe(string ffprobe,string file,string log,CancellationToken token)
    {
        var r=await Run(ffprobe,new[]{"-v","error","-show_entries","stream=codec_type,codec_name,codec_tag_string,width,height,pix_fmt,avg_frame_rate,nb_frames,start_time,duration,duration_ts,time_base,sample_rate,channels:format=duration","-of","json",file},log,token,TimeSpan.FromSeconds(45)).ConfigureAwait(false);
        Success(r,"FFprobe");return ParseProbe(r.Stdout);
    }
    private static async Task<string> Config(string ffprobe,string file,string log,CancellationToken token)
    {
        var r=await Run(ffprobe,new[]{"-v","error","-select_streams","v:0","-show_entries","stream=extradata","-show_data","-of","default=noprint_wrappers=1",file},log,token,TimeSpan.FromSeconds(45)).ConfigureAwait(false);
        Success(r,"Decoder configuration probe");
        if(!r.Stdout.Contains("00000000:",StringComparison.Ordinal)) throw new InvalidDataException("Missing decoder configuration.");
        return r.Stdout.Trim();
    }
    // Windows may still be releasing a handle just after the FFmpeg wait.
    // Retry only known run files, never recursive deletion or reparse points.
    internal static async Task<string?> CleanupStageAsync(string stage,IEnumerable<string> files)
    {
        string[] known=files.ToArray();
        Exception? last=null;
        for(int attempt=0;attempt<26;attempt++)
        {
            try
            {
                if(!Directory.Exists(stage))return null;
                if((File.GetAttributes(stage)&FileAttributes.ReparsePoint)!=0)
                    return "Staging retained: "+stage+" (unexpected staging link)";
                foreach(string name in known)
                {
                    if(Path.GetFileName(name)!=name)throw new InvalidDataException("Invalid staging filename.");
                    File.Delete(Path.Combine(stage,name));
                }
                Directory.Delete(stage,false);return null;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                last=ex;
                if(attempt<25)await Task.Delay(400).ConfigureAwait(false);
            }
        }
        return "Staging retained: "+stage+" ("+last?.Message+")";
    }
    public static async Task<CompileResult> RunAsync(CompilePlan plan,CompileSettings options,string ffmpeg,string ffprobe,
        string output,string logsRoot,string? sessionPath,IProgress<CompileProgress>? progress,CancellationToken cancellation)
    {
        var o=options.Normalized();
        var stopwatch=Stopwatch.StartNew();
        var id=DateTime.Now.ToString("yyyyMMdd-HHmmss",Inv)+"-"+Guid.NewGuid().ToString("N")[..12];
        string logs=Path.Combine(logsRoot,id),stage=Path.Combine(Path.GetDirectoryName(output)!,".TCE-compile-"+id);
        var jobs=plan.Segments;
        bool stageCreated=false,logsCreated=false,published=false,canceled=false;
        int done=0,cudaRetries=0; string report="";
        var warnings=new List<string>();var adjustments=new List<string>();double padding=0;
        var phaseClock=Stopwatch.StartNew();
        double encodeSeconds=0,joinSeconds=0,verifySeconds=0;
        string decoder="Not requested";
        long totalUs=0,completedUs=0;
        long[] activeUs=new long[jobs.Length];
        object progressLock=new();
        double encodeFraction=0;
        void Notify(int phase,int count,string detail,double fraction=-1,double speed=0)=>progress?.Report(new(phase,count,jobs.Length,detail,fraction,speed));
        void EncodeProgress(int i,long us,string detail,bool finished=false)
        {
            lock(progressLock)
            {
                if(finished){completedUs+=jobs[i].DurationUs;activeUs[i]=0;done++;}
                else activeUs[i]=Math.Clamp(us,0,jobs[i].DurationUs);
                double processed=completedUs+activeUs.Sum();
                encodeFraction=Math.Max(encodeFraction,Math.Clamp(processed/Math.Max(1,totalUs),0,1));
                Notify(1,done,detail,Math.Min(encodeFraction,done==jobs.Length?1:.999),processed/1e6/Math.Max(.001,phaseClock.Elapsed.TotalSeconds));
            }
        }
        Action<string> StageProgress(int phase,string detail,Stopwatch timer)=>line=>
        {
            if(MediaProgress.OutputMicroseconds(line) is long us)
                Notify(phase,jobs.Length,detail,Math.Clamp(us/(double)Math.Max(1,totalUs),0,1),us/1e6/Math.Max(.001,timer.Elapsed.TotalSeconds));
        };
        try
        {
            ValidateDestination(output);CheckSources(plan.Session);cancellation.ThrowIfCancellationRequested();
            if(Directory.Exists(logs)||Directory.Exists(stage)) throw new IOException("Compilation run folder already exists.");
            Directory.CreateDirectory(logs);logsCreated=true;
            await File.WriteAllTextAsync(Path.Combine(logs,"session.txt"),sessionPath??"(untitled)",cancellation).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(logs,"settings.txt"),output+"\n"+JsonSerializer.Serialize(o,new JsonSerializerOptions{WriteIndented=true})+"\n"+plan.DateNote,cancellation).ConfigureAwait(false);
            Directory.CreateDirectory(stage);stageCreated=true;
            Notify(0,0,"Checking FFmpeg and source recordings");
            var ffversion=await Run(ffmpeg,new[]{"-version"},Path.Combine(logs,"ffmpeg-version.txt"),cancellation,TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            Success(ffversion,"FFmpeg");
            Success(await Run(ffprobe,new[]{"-version"},Path.Combine(logs,"ffprobe-version.txt"),cancellation,TimeSpan.FromSeconds(15)).ConfigureAwait(false),"FFprobe");
            // Probe once per approved source. Keep the reviewed session immutable.
            var media=new Dictionary<string,Media>(ReviewQueue.Paths);
            var normalized=new List<CompileSegment>();
            for(int i=0;i<jobs.Length;i++)
            {
                cancellation.ThrowIfCancellationRequested();var j=jobs[i];
                if(!media.TryGetValue(j.Source,out var m))
                {
                    if(!j.Fingerprint.Matches(j.Source)) throw new IOException("Source changed: "+j.Source);
                    Notify(0,i,"Checking "+Path.GetFileName(j.Source));
                    m=await Probe(ffprobe,j.Source,Path.Combine(logs,$"{i+1:D6}-source.txt"),cancellation).ConfigureAwait(false);media[j.Source]=m;
                }
                j=ConstrainTail(j,Num(m.Video,"duration"),m.Container,Num(m.Video,"start_time"),out string? warning);
                if(warning is not null)
                {
                    if(warning.StartsWith("Short final-frame padding:",StringComparison.Ordinal)&&j.End/1000d-Num(m.Video,"duration")<=.050001)
                    { adjustments.Add(warning);padding+=j.End/1000d-Num(m.Video,"duration"); }
                    else warnings.Add(warning);
                }
                normalized.Add(j with { HasAudio=m.AudioCount>0,CudaEligible=Field(m.Video,"pix_fmt") is "yuv420p" or "nv12" });
            }
            jobs=CompilePlan.TimeAndFade(normalized,o,plan.DateEligible);
            await File.WriteAllLinesAsync(Path.Combine(logs,"plan.tsv"),jobs.Select((j,i)=>$"{StageName(i,o.Codec)}\t{j.Source}\t{j.Start}\t{j.End}\t{j.Frames}\t{j.Samples}\t{j.FadeIn}\t{j.FadeOut}"),cancellation).ConfigureAwait(false);
            if(warnings.Count>0) await File.WriteAllLinesAsync(Path.Combine(logs,"duration-warnings.txt"),warnings,cancellation).ConfigureAwait(false);
            if(adjustments.Count>0) await File.WriteAllLinesAsync(Path.Combine(logs,"duration-adjustments.txt"),adjustments,cancellation).ConfigureAwait(false);
            totalUs=jobs.Sum(j=>j.DurationUs);
            var configs=new string[jobs.Length];
            using(var workers=CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                Exception? workerError=null;int next=-1;
                async Task Worker()
                {
                    try
                    {
                        while(true)
                        {
                            workers.Token.ThrowIfCancellationRequested();int i=Interlocked.Increment(ref next);
                            if(i>=jobs.Length) return;
                            var j=jobs[i];string file=Path.Combine(stage,StageName(i,o.Codec)),log=Path.Combine(logs,$"{i+1:D6}");
                            if(!j.Fingerprint.Matches(j.Source)) throw new IOException("Source changed: "+j.Source);
                            string detail="Encoding "+Path.GetFileName(j.Source);
                            EncodeProgress(i,0,detail);
                            Action<string> onLine=line=>{if(MediaProgress.OutputMicroseconds(line) is long us)EncodeProgress(i,us,detail);};
                            bool cuda=o.Nvenc&&o.CudaDecode&&j.CudaEligible;
                            var r=await Run(ffmpeg,MediaProgress.WithProgress(EncodeArguments(o,j,file,cuda)),log+"-encode.txt",workers.Token,TimeSpan.FromMinutes(15),onLine).ConfigureAwait(false);
                            if(r.ExitCode!=0&&cuda)
                            {
                                workers.Token.ThrowIfCancellationRequested();File.Delete(file);Interlocked.Increment(ref cudaRetries);
                                EncodeProgress(i,0,"Retrying CPU decode: "+Path.GetFileName(j.Source));
                                r=await Run(ffmpeg,MediaProgress.WithProgress(EncodeArguments(o,j,file,false)),log+"-cpu-decode-retry.txt",workers.Token,TimeSpan.FromMinutes(15),onLine).ConfigureAwait(false);
                            }
                            Success(r,"Encoding "+Path.GetFileName(j.Source));
                            VerifyMedia(await Probe(ffprobe,file,log+"-output.txt",workers.Token).ConfigureAwait(false),o,j.Frames,j.Samples,false);
                            if(o.Codec!=CompileCodec.H264) configs[i]=await Config(ffprobe,file,log+"-config.txt",workers.Token).ConfigureAwait(false);
                            if(!j.Fingerprint.Matches(j.Source)) throw new IOException("Source changed during encoding: "+j.Source);
                            EncodeProgress(i,j.DurationUs,"Verified "+Path.GetFileName(j.Source),true);
                        }
                    }
                    catch(Exception ex)
                    {
                        if(ex is not OperationCanceledException || !workers.IsCancellationRequested)
                            Interlocked.CompareExchange(ref workerError,ex,null);
                        workers.Cancel();
                    }
                }
                phaseClock.Restart();Notify(1,0,"Encoding retained segments",0);
                await Task.WhenAll(Enumerable.Range(0,Math.Min(o.Workers,jobs.Length)).Select(_=>Worker())).ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                if(workerError is not null) throw new IOException(workerError.Message,workerError);
                if(done!=jobs.Length) throw new IOException("Incomplete compilation staging.");
            }
            if(o.Codec!=CompileCodec.H264&&configs.Any(c=>string.IsNullOrEmpty(c)||c!=configs[0]))
                throw new InvalidDataException("Segment decoder configurations differ; safe stream-copy join refused.");
            string manifest=Path.Combine(stage,"concat.txt"),final=Path.Combine(stage,"compiled.mp4");
            await File.WriteAllTextAsync(manifest,Manifest(jobs,o.Codec),new UTF8Encoding(false),cancellation).ConfigureAwait(false);
            encodeSeconds=phaseClock.Elapsed.TotalSeconds;phaseClock.Restart();
            string joining="Joining video and encoding continuous AAC audio";
            Notify(2,done,joining,0);
            Success(await Run(ffmpeg,MediaProgress.WithProgress(JoinArguments(o,manifest,final,output,MediaProgress.Version(ffversion.Stdout))),Path.Combine(logs,"concat.txt"),cancellation,TimeSpan.FromHours(2),StageProgress(2,joining,phaseClock)).ConfigureAwait(false),"Joining");
            joinSeconds=phaseClock.Elapsed.TotalSeconds;phaseClock.Restart();
            Notify(3,done,"Verifying compiled MP4");
            long frames=jobs.Sum(j=>j.Frames);
            VerifyMedia(await Probe(ffprobe,final,Path.Combine(logs,"final-probe.txt"),cancellation).ConfigureAwait(false),o,frames,CompilePlan.FrameSamples(frames),true);
            if(o.VerifyDecode)
            {
                ProcessResult? verification=null;
                if(o.VerifyCuda)
                {
                    string detail="Full decode verification (NVIDIA CUDA)";
                    Notify(3,done,detail,0);
                    var attempt=Stopwatch.StartNew();
                    try
                    {
                        verification=await Run(ffmpeg,VerifyArguments(final,true),Path.Combine(logs,"decode-verify-cuda.txt"),cancellation,TimeSpan.FromHours(4),StageProgress(3,detail,attempt)).ConfigureAwait(false);
                    }
                    catch(Exception ex) when(ex is not OperationCanceledException)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        await File.WriteAllTextAsync(Path.Combine(logs,"decode-verify-cuda-error.txt"),ex.ToString(),cancellation).ConfigureAwait(false);
                        verification=new ProcessResult(-1,"",ex.Message);
                    }
                    if(verification.ExitCode==0) decoder="NVIDIA CUDA";
                }
                if(verification is null||verification.ExitCode!=0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    decoder=verification is null?"CPU":"CPU (CUDA fallback)";
                    string detail="Full decode verification ("+decoder+")";
                    Notify(3,done,detail,0);
                    var attempt=Stopwatch.StartNew();
                    verification=await Run(ffmpeg,VerifyArguments(final,false),Path.Combine(logs,"decode-verify.txt"),cancellation,TimeSpan.FromHours(4),StageProgress(3,detail,attempt)).ConfigureAwait(false);
                }
                Success(verification,"Full decode verification");
            }
            verifySeconds=phaseClock.Elapsed.TotalSeconds;
            CheckSources(plan.Session);ValidateDestination(output);cancellation.ThrowIfCancellationRequested();
            long bytes=new FileInfo(final).Length;
            Notify(4,done,"Publishing verified MP4");
            cancellation.ThrowIfCancellationRequested();
            // No overwrite even if another process creates the output after preflight.
            File.Move(final,output,false);published=true;
            report=$"Compiled {jobs.Length:N0} retained segments.\nExcluded recordings: {plan.Excluded:N0}\nEncoder: {o.Encoder} | Target: {o.Mbps} Mbps | Workers: {o.Workers}\nRuntime: {TimeSpan.FromTicks(CompilePlan.FrameUs(frames)*10):g} | Frames: {frames:N0}\nOutput size: {bytes/1e9:0.000} GB\nAudio: AAC 192 kbps | {o.Layout} | 48 kHz\nOpening / closing / date / audio fades: {o.OpeningFade} / {o.ClosingFade} / {o.DateFades&&plan.DateEligible} / {o.AudioFades} | {o.FadeMs} ms\nCUDA decode retries: {cudaRetries:N0}\nFull decode verification: {o.VerifyDecode} ({decoder})\nEncoding: {TimeSpan.FromSeconds(encodeSeconds):g} | Joining: {TimeSpan.FromSeconds(joinSeconds):g} | Verification: {TimeSpan.FromSeconds(verifySeconds):g}\nMinor duration adjustments: {adjustments.Count:N0} ({padding:0.000} sec total)\nDuration warnings: {warnings.Count:N0}\nOutput: {output}\nOriginals untouched. No individual edited clips required.";
        }
        catch(Exception ex)
        {
            canceled=!published&&cancellation.IsCancellationRequested;
            report=published?"Output published; subsequent warning: "+ex.Message:
                (canceled?"Compilation canceled.":"Compilation failed: "+ex.Message)+"\nNo output published. Originals untouched.";
        }
        if(stageCreated)
        {
            if(published||canceled)
            {
                var cleanup=await CleanupStageAsync(stage,Enumerable.Range(0,jobs.Length).Select(i=>StageName(i,o.Codec)).Concat(new[]{"concat.txt","compiled.mp4"})).ConfigureAwait(false);if(cleanup is not null) report+="\n"+cleanup;
            }
            else report+="\nStaging retained for diagnosis: "+stage;
        }
        if(published)
        {
            // Legacy .tce history is separate; do not change finalization statistics.
            try
            {
                string hist=Path.Combine(Path.GetDirectoryName(logsRoot)!,"CompileHistory");
                Directory.CreateDirectory(hist);
                string path=Path.Combine(hist,"Compiled-"+id+".tce");
                EditorSessionFile.Write(path,EditorSessionCodec.Encode(plan.Session),null);
                report+="\nHistory snapshot: "+path;
            }
            catch(Exception ex){report+="\nVideo published, but history snapshot failed: "+ex.Message;}
        }
        report+=$"\nElapsed: {stopwatch.Elapsed:g}\nLogs: {logs}";
        if(logsCreated)
        {
            try { await File.WriteAllTextAsync(Path.Combine(logs,"summary.txt"),"Status: "+(published?"SUCCESS":canceled?"CANCELED":"FAILED")+"\n"+report,CancellationToken.None).ConfigureAwait(false); }
            catch(Exception ex){report+="\nCould not write summary: "+ex.Message;}
        }
        return new(published,canceled,output,logs,report,stopwatch.ElapsedMilliseconds);
    }
}
