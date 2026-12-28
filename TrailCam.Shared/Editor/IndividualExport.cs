using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace TrailCam.Shared.Editor;

// Legacy finalization is separate from direct compilation: full clips are copied,
// partial clips are encoded in their native dimensions and timing, without fades.
public sealed record ExportSettings(bool Nvenc=true,int Workers=2,int Quality=0,string CustomMbps="6")
{
    public decimal CustomRate => decimal.TryParse(CustomMbps,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var r)&&r>=.1m&&r<=100m?r:6;
    public long Rate(long source) => Quality switch
    {
        1=>4000000,2=>6000000,3=>8000000,4=>10000000,5=>12000000,
        6=>(long)(CustomRate*1000000m),_=>source>0?source:6000000
    };
}
public sealed record ExportJob(string Source,SourceFingerprint Fingerprint,string Name,long Start,long End,bool Copy);
public sealed record ExportPlan(EditorSession Session,ExportJob[] Jobs,int Excluded)
{
    public static ExportPlan Build(EditorSession session)
    {
        if(session.Recordings.Length==0)throw new InvalidOperationException("Select recordings first.");
        var jobs=new List<ExportJob>();var names=new HashSet<string>(ReviewQueue.Paths);var sources=new HashSet<string>(ReviewQueue.Paths);
        int excluded=0;
        foreach(var r in session.Recordings)
        {
            if(!sources.Add(r.Path))throw new InvalidDataException("Duplicate source: "+r.Path);
            var p=r.Plan;
            if(p.Decision==ReviewDecision.Excluded){excluded++;continue;}
            if(p.Decision!=ReviewDecision.Approved||p.PendingGap.HasValue||p.Length<=0)
                throw new InvalidOperationException("Review every recording before exporting.");
            var segments=p.Segments();
            if(segments.Count==0)throw new InvalidDataException("No retained intervals: "+r.Path);
            bool full=segments.Count==1&&segments[0].Start==0&&segments[0].End==p.Length;
            for(int i=0;i<segments.Count;i++)
            {
                var part=segments[i];
                if(part.Start<0||part.End>p.Length||part.Length<=0)throw new InvalidDataException("Invalid interval.");
                string suffix=segments.Count>1?$"-seg{i+1:D2}":part.Start==0?"-early-departure":part.End==p.Length?"-late-arrival":"-trimmed";
                string name=full?Path.GetFileName(r.Path):Path.GetFileNameWithoutExtension(r.Path)+suffix+".mp4";
                if(string.IsNullOrWhiteSpace(name)||!names.Add(name))throw new IOException("Duplicate export filename: "+name+". Rename the source copies or use direct compilation.");
                jobs.Add(new(r.Path,r.Fingerprint,name,part.Start,part.End,full));
                if(jobs.Count>100000)throw new IOException("Export limited to 100,000 clips.");
            }
        }
        if(jobs.Count==0)throw new InvalidOperationException("No approved footage to export.");
        return new(session,jobs.ToArray(),excluded);
    }
    public void ValidateDestination(string folder)
    {
        if(!Path.IsPathFullyQualified(folder)||!Directory.Exists(folder))throw new IOException("Select an existing output folder.");
        foreach(var job in Jobs)
        {
            string file=Path.Combine(folder,job.Name);
            if(File.Exists(file)||Directory.Exists(file))throw new IOException("Output already exists: "+file+". Nothing will be overwritten.");
        }
    }
}
public sealed record ExportResult(bool Success,bool Canceled,string Folder,string Logs,string Report,long ElapsedMs,ulong Bytes);
public static class IndividualExporter
{
    private static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
    private static string Sec(long ms)=>(ms/1000m).ToString("0.000",CultureInfo.InvariantCulture);
    public static string[] EncodeArgs(ExportJob j,string target,bool gpu,long rate,string ffmpegVersion="(version unavailable)")
    {
        var args=new List<string>{"-hide_banner","-v","error","-nostdin","-n","-ss",Sec(j.Start),"-accurate_seek","-threads","2","-i",j.Source,"-t",Sec(j.End-j.Start),
            "-map","0:v:0","-map","0:a:0?","-map_metadata","0","-map_chapters","-1","-c:v",gpu?"h264_nvenc":"libx264"};
        args.AddRange(gpu?new[]{"-preset","p5","-tune","hq","-rc","vbr"}:new[]{"-preset","fast","-threads","4"});
        args.AddRange(new[]{"-b:v",N(rate),"-maxrate",N(rate+rate/3),"-bufsize",N(rate*2),"-pix_fmt","yuv420p","-fps_mode","vfr",
            "-c:a","aac","-b:a","64k","-movflags","+faststart"});
        args.AddRange(MediaProgress.Metadata(j.Name,ffmpegVersion));args.Add(target);
        return args.ToArray();
    }
    private sealed record Media(string Codec,long Width,long Height,long Rate,double Duration,bool Audio,long Channels,long SampleRate);
    private static async Task<ProcessResult> Run(string exe,string[] args,string log,CancellationToken ct,TimeSpan timeout,Action<string>? stdoutLine=null)
    {
        await File.WriteAllTextAsync(log+".args.json",JsonSerializer.Serialize(args),ct).ConfigureAwait(false);
        var r=await ProcessRunner.RunAsync(exe,args,ct,timeout,stdoutLine).ConfigureAwait(false);
        await File.WriteAllTextAsync(log,$"Exit code: {r.ExitCode}\n{r.Stdout}\n{r.Stderr}",CancellationToken.None).ConfigureAwait(false);
        return r;
    }
    private static string Field(JsonElement j,string key)=>j.TryGetProperty(key,out var v)?v.ToString():"";
    private static long Num(JsonElement j,string key)=>long.TryParse(Field(j,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out long n)?n:0;
    private static async Task<Media> Probe(string exe,string path,string log,CancellationToken ct)
    {
        var r=await Run(exe,["-v","error","-show_entries","stream=codec_type,codec_name,width,height,bit_rate,channels,sample_rate:format=duration","-of","json",path],log,ct,TimeSpan.FromSeconds(45)).ConfigureAwait(false);
        if(r.ExitCode!=0)throw new IOException("FFprobe failed: "+path);
        using var doc=JsonDocument.Parse(r.Stdout);
        var streams=doc.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var v=streams.FirstOrDefault(x=>Field(x,"codec_type")=="video");
        var a=streams.FirstOrDefault(x=>Field(x,"codec_type")=="audio");
        if(v.ValueKind==JsonValueKind.Undefined||Num(v,"width")<=0||Num(v,"height")<=0||
            !double.TryParse(Field(doc.RootElement.GetProperty("format"),"duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out double duration)||!double.IsFinite(duration)||duration<=0)
            throw new InvalidDataException("Invalid media: "+path);
        return new(Field(v,"codec_name"),Num(v,"width"),Num(v,"height"),Num(v,"bit_rate"),duration,a.ValueKind!=JsonValueKind.Undefined,
            a.ValueKind==JsonValueKind.Undefined?0:Num(a,"channels"),a.ValueKind==JsonValueKind.Undefined?0:Num(a,"sample_rate"));
    }
    private static void CheckSources(EditorSession s)
    {
        foreach(var r in s.Recordings)if(!r.Fingerprint.Matches(r.Path))throw new IOException("Source changed or missing: "+r.Path);
    }
    private static async Task Copy(ExportJob j,string dest,CancellationToken ct)
    {
        await using var src=new FileStream(j.Source,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,true);
        await using var target=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024,true);
        await src.CopyToAsync(target,1024*1024,ct).ConfigureAwait(false);
        await target.FlushAsync(ct).ConfigureAwait(false);
        if(target.Length!=j.Fingerprint.Bytes)throw new IOException("Copied file size mismatch.");
    }
    public static async Task<ExportResult> RunAsync(ExportPlan plan,ExportSettings options,string ffmpeg,string ffprobe,
        string folder,string logsRoot,string? sessionPath,IProgress<CompileProgress>? progress,CancellationToken ct)
    {
        var sw=Stopwatch.StartNew();string id=DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N")[..12];
        string logs=Path.Combine(logsRoot,id),stage=Path.Combine(folder,".TCE-export-"+id);
        var jobs=plan.Jobs;var published=new List<(string Name,SourceFingerprint Fingerprint)>();
        int done=0,copies=0,gpuCount=0,cpuCount=0,retries=0;ulong bytes=0;bool success=false,canceled=false,stageCreated=false,logsCreated=false;
        string report="";
        long totalUs=jobs.Sum(j=>(j.End-j.Start)*1000),completed=0;
        var active=new long[jobs.Length];object progressLock=new();
        void Notify(int phase,string detail)=>progress?.Report(new(phase,Volatile.Read(ref done),jobs.Length,detail));
        void Report(int i,long us,string detail,bool finished=false)
        {
            lock(progressLock)
            {
                if(finished){completed+=(jobs[i].End-jobs[i].Start)*1000;active[i]=0;done++;}
                else active[i]=Math.Clamp(us,0,(jobs[i].End-jobs[i].Start)*1000);
                double processed=completed+active.Sum();
                progress?.Report(new(1,done,jobs.Length,detail,Math.Min(done==jobs.Length?1:.999,processed/Math.Max(1,totalUs)),processed/1e6/Math.Max(.001,sw.Elapsed.TotalSeconds)));
            }
        }
        try
        {
            plan.ValidateDestination(folder);CheckSources(plan.Session);ct.ThrowIfCancellationRequested();
            if(Directory.Exists(logs)||Directory.Exists(stage))throw new IOException("Run folder collision.");
            Directory.CreateDirectory(logs);logsCreated=true;Directory.CreateDirectory(stage);stageCreated=true;
            await File.WriteAllTextAsync(Path.Combine(logs,"session.txt"),sessionPath??"(untitled)",ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(logs,"settings.txt"),folder+"\n"+JsonSerializer.Serialize(options),ct).ConfigureAwait(false);
            await File.WriteAllLinesAsync(Path.Combine(logs,"plan.tsv"),jobs.Select(j=>$"{j.Name}\t{j.Source}\t{j.Start}\t{j.End}\t{j.Copy}"),ct).ConfigureAwait(false);
            var version=await Run(ffmpeg,["-version"],Path.Combine(logs,"ffmpeg-version.txt"),ct,TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            if(version.ExitCode!=0)throw new IOException("FFmpeg version check failed.");
            string ffmpegVersion=MediaProgress.Version(version.Stdout);
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                int next=-1;Exception? error=null;
                async Task Worker()
                {
                    try
                    {
                        while(true)
                        {
                            stop.Token.ThrowIfCancellationRequested();int i=Interlocked.Increment(ref next);if(i>=jobs.Length)return;
                            var j=jobs[i];string temp=Path.Combine(stage,j.Name),log=Path.Combine(logs,$"{i+1:D6}");
                            if(!j.Fingerprint.Matches(j.Source))throw new IOException("Source changed: "+j.Source);
                            string detail=(j.Copy?"Copying ":"Encoding ")+j.Name;
                            Report(i,0,detail);
                            Action<string> onLine=line=>{if(MediaProgress.OutputMicroseconds(line) is long us)Report(i,us,detail);};
                            if(j.Copy)
                            {
                                await Copy(j,temp,stop.Token).ConfigureAwait(false);Interlocked.Increment(ref copies);
                                await File.WriteAllTextAsync(log+"-result.txt","Copied unchanged: "+j.Name,stop.Token).ConfigureAwait(false);
                            }
                            else
                            {
                                var source=await Probe(ffprobe,j.Source,log+"-source.txt",stop.Token).ConfigureAwait(false);
                                if(j.End/1000d>source.Duration+.250001)throw new InvalidDataException("Retained interval exceeds source duration: "+j.Name);
                                long rate=options.Rate(source.Rate);
                                bool gpu=options.Nvenc;ProcessResult encode;
                                if(gpu)
                                {
                                    encode=await Run(ffmpeg,MediaProgress.WithProgress(EncodeArgs(j,temp,true,rate,ffmpegVersion)),log+"-nvenc.txt",stop.Token,TimeSpan.FromMinutes(15),onLine).ConfigureAwait(false);
                                    if(encode.ExitCode!=0)
                                    {
                                        stop.Token.ThrowIfCancellationRequested();File.Delete(temp);gpu=false;Interlocked.Increment(ref retries);
                                        encode=await Run(ffmpeg,MediaProgress.WithProgress(EncodeArgs(j,temp,false,rate,ffmpegVersion)),log+"-cpu.txt",stop.Token,TimeSpan.FromMinutes(15),onLine).ConfigureAwait(false);
                                    }
                                }
                                else encode=await Run(ffmpeg,MediaProgress.WithProgress(EncodeArgs(j,temp,false,rate,ffmpegVersion)),log+"-cpu.txt",stop.Token,TimeSpan.FromMinutes(15),onLine).ConfigureAwait(false);
                                if(encode.ExitCode!=0)throw new IOException("Encoding failed: "+j.Name+" | "+encode.Stderr[..Math.Min(1000,encode.Stderr.Length)]);
                                var output=await Probe(ffprobe,temp,log+"-output.txt",stop.Token).ConfigureAwait(false);
                                if(output.Codec!="h264"||output.Width!=source.Width||output.Height!=source.Height||output.Audio!=source.Audio||
                                    (source.Audio&&(output.Channels!=source.Channels||output.SampleRate!=source.SampleRate))||
                                    Math.Abs(output.Duration-(j.End-j.Start)/1000d)>.250001)
                                    throw new InvalidDataException("Export format/duration verification failed: "+j.Name);
                                if(gpu)Interlocked.Increment(ref gpuCount);else Interlocked.Increment(ref cpuCount);
                            }
                            if(!j.Fingerprint.Matches(j.Source))throw new IOException("Source changed during export: "+j.Source);
                            Report(i,(j.End-j.Start)*1000,"Verified "+j.Name,true);
                        }
                    }
                    catch(Exception ex)
                    {
                        if(ex is not OperationCanceledException||!stop.IsCancellationRequested)Interlocked.CompareExchange(ref error,ex,null);
                        stop.Cancel();
                    }
                }
                await Task.WhenAll(Enumerable.Range(0,Math.Min(Math.Clamp(options.Workers,1,4),jobs.Length)).Select(_=>Worker())).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if(error is not null)throw new IOException(error.Message,error);
                if(done!=jobs.Length)throw new IOException("Not all clips staged.");
            }
            CheckSources(plan.Session);plan.ValidateDestination(folder);ct.ThrowIfCancellationRequested();
            Notify(4,"Publishing verified individual clips");ct.ThrowIfCancellationRequested();
            // After publish starts, finish or roll back this run; never overwrite.
            foreach(var j in jobs)
            {
                string src=Path.Combine(stage,j.Name),dst=Path.Combine(folder,j.Name);
                var fp=SourceFingerprint.Read(src)??throw new IOException("Staged file missing: "+j.Name);
                File.Move(src,dst,false);published.Add((j.Name,fp));bytes+=(ulong)fp.Bytes;
            }
            success=true;
            report=$"Finalized {jobs.Length:N0} videos.\nCopied: {copies} | NVENC: {gpuCount} | CPU: {cpuCount} | Excluded sources: {plan.Excluded}\nNVENC fallback attempts: {retries}\nOutput size: {bytes/1e9:0.000} GB\nOriginals untouched.\nOutput: {folder}";
        }
        catch(Exception ex)
        {
            canceled=ct.IsCancellationRequested&&published.Count==0;
            report=canceled?"Finalization canceled.":"Finalization failed: "+ex.Message;
            // Roll back only files known to have been published by this run and still
            // matching their staging fingerprint. Never delete someone else's file.
            foreach(var entry in published.AsEnumerable().Reverse())
            {
                try
                {
                    string path=Path.Combine(folder,entry.Name),back=Path.Combine(stage,entry.Name);
                    if(!entry.Fingerprint.Matches(path))throw new IOException("Published file changed.");
                    File.Move(path,back,false);
                }
                catch(Exception rollback){report+="\nPartial output retained: "+entry.Name+" ("+rollback.Message+")";}
            }
            bytes=0;report+="\nOriginals untouched.";
        }
        if(stageCreated)
        {
            if(success||canceled)
            {
                var warning=await DirectCompiler.CleanupStageAsync(stage,jobs.Select(j=>j.Name)).ConfigureAwait(false);
                if(warning is not null)report+="\n"+warning;
            }
            else report+="\nStaging retained for diagnosis: "+stage;
        }
        long elapsed=sw.ElapsedMilliseconds;
        report+=$"\nElapsed: {TimeSpan.FromMilliseconds(elapsed):g}\nLogs: {logs}";
        if(success)
        {
            try
            {
                string hist=Path.Combine(Path.GetDirectoryName(logsRoot)!,"History");Directory.CreateDirectory(hist);
                string path=Path.Combine(hist,"Finalized-"+id+".tce");
                var render=plan.Session.Render with {Completed=true,LastReport=report,RenderMs=elapsed,OutputKnown=true,OutputBytes=bytes,
                    Encoder=options.Nvenc?0:1,Workers=options.Workers==4?2:options.Workers==2?1:0,Quality=options.Quality,CustomMbps=options.CustomMbps};
                EditorSessionFile.Write(path,EditorSessionCodec.Encode(plan.Session with {Destination=folder,Render=render}),null);
                report+="\nHistory snapshot: "+path;
            }
            catch(Exception ex){report+="\nOutput published, but history snapshot failed: "+ex.Message;}
        }
        if(logsCreated)
        {
            try {await File.WriteAllTextAsync(Path.Combine(logs,"summary.txt"),"Status: "+(success?"SUCCESS":canceled?"CANCELED":"FAILED")+"\n"+report,CancellationToken.None).ConfigureAwait(false);}
            catch(Exception ex){report+="\nCould not write summary: "+ex.Message;}
        }
        return new(success,canceled,folder,logs,report,elapsed,bytes);
    }
}
