using System.Reflection;
using System.Text;
using TrailCam.Shared;
using TrailCam.Shared.Ocr;
using TrailCam.Shared.Editor;

// A controlled child executable for checking stdout/stderr, failures and cancellation.
if (args.Length > 0 && args[0] == "--child-output")
{
    Console.WriteLine(args[1]);
    Console.Error.WriteLine("child error");
    return 7;
}
if (args.Length > 0 && args[0] == "--child-wait")
{
    await Task.Delay(TimeSpan.FromSeconds(30));
    return 0;
}

var temp = Path.Combine(Path.GetTempPath(), "TCS-2.0-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
int checks = 0;
try
{
    void Check(bool result, string label)
    {
        if (!result) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
        checks++;
    }
    Check(BuildInfo.Version == "2.0.0", "suite release version");
    Check(BuildInfo.OrganizerVersion == "2.0.0", "Organizer release version");
    Check(BuildInfo.EditorVersion == "2.0.0", "Editor release version");
    Check(MediaProgress.OutputMicroseconds("out_time_us=1234567")==1234567 && MediaProgress.OutputMicroseconds("out_time_us=N/A")==null,"FFmpeg progress parsing");
    var verifyArgs=DirectCompiler.VerifyArguments("output.mp4",true);
    Check(verifyArgs.Contains("-xerror")&&verifyArgs.Contains("cuda")&&Array.IndexOf(verifyArgs,"-hwaccel")<Array.IndexOf(verifyArgs,"-i")&&verifyArgs.Contains("0:a:0"),"strict CUDA video + audio verification");
    Check(!DirectCompiler.VerifyArguments("output.mp4",false).Contains("-hwaccel"),"CPU verification fallback arguments");
    Check(MediaProgress.Metadata("Test Video.mp4","9.1").Contains("title=Test Video")&&MediaProgress.Metadata("Test Video.mp4","9.1").Contains("encoding_tool=FFmpeg 9.1"),"native MP4 metadata");
    Check(SettingsStore.For(AppKind.Editor).PathName.EndsWith(Path.Combine("TrailCamSuite","TCE","settings.json")),"stable editor production data root");
    string oldData=Path.Combine(temp,"TrailCamSuite","2.0-dev","TCE");
    var oldStore=new SettingsStore(Path.Combine(oldData,"settings.json"));
    oldStore.Save(new AppSettings{Editor=new EditorPreferences{BufferSeconds=3}});
    string oldHistory=Path.Combine(oldData,"CompileHistory");
    Directory.CreateDirectory(oldHistory);File.WriteAllText(Path.Combine(oldHistory,"sample.tce"),"fixture");
    var newStore=new SettingsStore(Path.Combine(temp,"production","TCE","settings.json"));
    UserDataMigration.Copy(AppKind.Editor,newStore,[oldData],temp);
    Check(newStore.Load().Settings.Editor?.BufferSeconds==3&&File.Exists(Path.Combine(oldHistory,"sample.tce"))&&File.Exists(Path.Combine(temp,"production","TCE","CompileHistory","sample.tce")),"non-destructive migration");
    // Legacy C++ std::quoted fixture, including a Unicode Windows path,
    // an embedded quote, backslashes and a multiline historical report.
    string legacy1 = """
        TCE_SESSION 1
        "E:\\TrailCam Output"
        0 7100 1 0 1 2 0
        "6"
        "Prior \"report\"
        Line two"
        2
        "E:\\Recordings\\café.mp4"
        12345 133900000000000000
        25000 1000 3000 22000 0 -1 1 1 1
        9000 14000
        "E:\\Recordings\\second.mp4"
        54321 133900000000000001
        0 2000 -1 -1 -1 -1 0 0 0
        END
        """;
    var parsed1 = EditorSessionCodec.Decode(Encoding.UTF8.GetBytes(legacy1));
    Check(parsed1.Format == 1 && parsed1.Order == QueueOrder.Name && parsed1.Selected == 0 &&
        parsed1.Playhead == 7100 && parsed1.Muted && parsed1.Recordings[0].Path == @"E:\Recordings\café.mp4" &&
        parsed1.Destination == @"E:\TrailCam Output" && parsed1.Render.LastReport.Contains("Prior \"report\"") &&
        parsed1.Render.LastReport.Contains("Line two"), "legacy v1 quoted paths, report, playhead and mute");
    Check(parsed1.Recordings[0].Plan.Kind == ReviewKind.Split &&
        parsed1.Recordings[0].Plan.Segments().SequenceEqual(new[] { new EditInterval(2000,10000), new EditInterval(13000,23000) }) &&
        parsed1.Recordings[1].Plan.Length == 0, "legacy accepted split and unknown duration");
    var parsed2 = EditorSessionCodec.Decode(EditorSessionCodec.Encode(parsed1 with
    {
        ReviewMs = 1234, Render = parsed1.Render with { RenderMs = 456, OutputBytes = 789, OutputKnown = true }
    }));
    Check(parsed2.Format == 2 && parsed2.ReviewMs == 1234 && parsed2.Render.RenderMs == 456 &&
        parsed2.Render.OutputBytes == 789 && parsed2.Render.OutputKnown, "v2 historical statistics retained");
    var parsed3 = EditorSessionCodec.Decode(EditorSessionCodec.Encode(parsed2 with { Order = QueueOrder.Manual }));
    var parsed4 = EditorSessionCodec.Decode(EditorSessionCodec.Encode(parsed3 with { Order = QueueOrder.NameDown }));
    Check(parsed3.Format == 3 && parsed3.Order == QueueOrder.Manual && parsed4.Format == 4 && parsed4.Order == QueueOrder.NameDown &&
        parsed4.Recordings.Select(r => r.Path).SequenceEqual(parsed1.Recordings.Select(r => r.Path)),
        "v3/v4 queue ordering and exact row order round trip");
    Check(EditorSessionCodec.Decode(EditorSessionCodec.Encode(parsed4 with { Order = QueueOrder.Name }, 4)).Format == 4,
        "in-place save never downgrades wire format");
    var unfinishedPlan = parsed4.Recordings[0].Plan with { Decision = ReviewDecision.Pending, ActiveGap = -1, PendingGap = 19000 };
    var excludedPlan = parsed4.Recordings[1].Plan with { Length = 25100, Decision = ReviewDecision.Excluded, Touched = true };
    var pendingSnapshot = parsed4 with { Recordings = [parsed4.Recordings[0] with { Plan = unfinishedPlan }, parsed4.Recordings[1] with { Plan = excludedPlan }] };
    var restoredSnapshot = EditorSessionCodec.Decode(EditorSessionCodec.Encode(pendingSnapshot));
    Check(restoredSnapshot.Recordings[0].Plan.PendingGap == 19000 &&
        restoredSnapshot.Recordings[0].Plan.Decision == ReviewDecision.Pending &&
        restoredSnapshot.Recordings[1].Plan.Decision == ReviewDecision.Excluded &&
        restoredSnapshot.Recordings[0].Plan.Gaps.SequenceEqual(unfinishedPlan.Gaps),
        "unfinished gap, excluded state and raw gap round trip");
    bool RejectSession(string content)
    {
        try { EditorSessionCodec.Decode(Encoding.UTF8.GetBytes(content)); return false; }
        catch (InvalidDataException) { return true; }
    }
    Check(RejectSession(legacy1.Replace("TCE_SESSION 1", "TCE_SESSION 5")) &&
        RejectSession(legacy1.Replace("END", "")) &&
        RejectSession(legacy1.Replace("25000 1000", "25000 999")) &&
        RejectSession(legacy1 + "\nextra"), "unsupported, truncated, invalid buffer and trailing data rejected");
    string mediaPath = Path.Combine(temp, "source.mp4"); File.WriteAllBytes(mediaPath, new byte[] { 1, 2, 3 });
    var fp = SourceFingerprint.Read(mediaPath) ?? throw new Exception("fingerprint missing");
    Check(fp.Bytes == 3 && fp.Matches(mediaPath), "initial source fingerprint verified");
    File.AppendAllText(mediaPath, "change");
    Check(!fp.Matches(mediaPath), "changed source fingerprint rejected");
    string sessionFile = Path.Combine(temp, "session.tce");
    string backupFile = EditorSessionFile.BackupPath(sessionFile, 2);
    var backupFolder = Path.Combine(temp, "Backups");
    Check(Path.GetDirectoryName(backupFile) == backupFolder &&
        Path.GetFileName(backupFile).StartsWith("session-backup-v2-") &&
        Path.GetFileName(EditorSessionFile.BackupPath(sessionFile, null)).StartsWith("session-backup-previous-") &&
        backupFile != EditorSessionFile.BackupPath(sessionFile, 2), "unique version and overwrite backup paths in Backups");
    var initialSessionBytes = EditorSessionCodec.Encode(parsed2);
    var diskFingerprint = EditorSessionFile.Write(sessionFile, initialSessionBytes, null);
    Check(EditorSessionFile.Read(sessionFile).Session.ReviewMs == 1234 && !Directory.Exists(backupFolder),
        "atomic initial session save and reopen without backup folder");
    var latestSessionBytes = EditorSessionCodec.Encode(parsed4);
    var latestFingerprint = EditorSessionFile.Write(sessionFile, latestSessionBytes, diskFingerprint, backupFile);
    Check(File.ReadAllBytes(backupFile).SequenceEqual(initialSessionBytes) &&
        File.ReadAllBytes(sessionFile).SequenceEqual(latestSessionBytes) && latestFingerprint.Matches(sessionFile),
        "atomic replacement creates subfolder and preserves compatibility backup");
    latestFingerprint = EditorSessionFile.Write(sessionFile, initialSessionBytes, latestFingerprint);
    Check(Directory.GetFiles(backupFolder).Length == 1 &&
        File.ReadAllBytes(backupFile).SequenceEqual(initialSessionBytes), "normal saves do not produce extra backups");
    // A blocked backup folder must not silently replace the saved session.
    string blocked = Path.Combine(temp, "blocked");
    Directory.CreateDirectory(blocked);
    string blockedSession = Path.Combine(blocked, "session.tce");
    var blockedFingerprint = EditorSessionFile.Write(blockedSession, initialSessionBytes, null);
    File.WriteAllText(Path.Combine(blocked, "Backups"), "not a directory");
    bool backupRejected = false;
    try { EditorSessionFile.Write(blockedSession, latestSessionBytes, blockedFingerprint, EditorSessionFile.BackupPath(blockedSession, 2)); }
    catch (IOException) { backupRejected = true; }
    Check(backupRejected && File.ReadAllBytes(blockedSession).SequenceEqual(initialSessionBytes) &&
        blockedFingerprint.Matches(blockedSession), "failed backup directory leaves original session intact");
    File.AppendAllText(sessionFile, "external");
    bool externalRejected = false;
    try { EditorSessionFile.Write(sessionFile, initialSessionBytes, latestFingerprint); }
    catch (IOException) { externalRejected = true; }
    Check(externalRejected && File.ReadAllText(sessionFile).EndsWith("external"), "external session change not overwritten");
    // Direct compiler plan: same queue order, buffered intervals, exact
    // frame/sample arithmetic, dates only on eligible chronological ordering.
    var cpOptions = new CompileSettings { Codec = CompileCodec.H264, Nvenc = false, Workers = 2 };
    var approved = new EditPlan { Length = 3000, Decision = ReviewDecision.Approved, BufferSeconds = 0,
        Gaps = System.Collections.Immutable.ImmutableArray.Create(new EditInterval(1000,2000)) };
    var approvedFull = new EditPlan { Length = 3000, Decision = ReviewDecision.Approved };
    string aPath = Path.Combine(temp, "2026-12-01_11-00-00.mp4"), bPath = Path.Combine(temp, "2026-12-02_11-00-00.mp4");
    var cpSession = parsed2 with { Order = QueueOrder.Name, Selected = 0, Playhead = 0, Recordings = [
        new(aPath,fp,approved), new(bPath,fp,approvedFull), new(Path.Combine(temp,"excluded.mp4"),fp,approvedFull with {Decision=ReviewDecision.Excluded})] };
    var cp = CompilePlan.Build(cpSession,cpOptions);
    Check(cp.Segments.Length==3 && cp.Excluded==1 && cp.DateEligible &&
        cp.Segments[0].FadeIn && !cp.Segments[0].FadeOut && !cp.Segments[1].FadeIn && cp.Segments[1].FadeOut &&
        cp.Segments[2].FadeIn && cp.Segments[2].FadeOut &&
        cp.Segments[1].Start==2000 && cp.Segments[2].Source==bPath,
        "compile plan preserves segment order and fades only across dates");
    Check(cp.Segments.Sum(j=>j.Samples)==CompilePlan.FrameSamples(cp.TotalFrames) &&
        cp.Segments.Sum(j=>j.DurationUs)==CompilePlan.FrameUs(cp.TotalFrames), "cumulative exact frame/sample timing");
    var manual=CompilePlan.Build(cpSession with {Order=QueueOrder.Manual},cpOptions);
    var mixed=CompilePlan.Build(cpSession with {Recordings=[cpSession.Recordings[0],cpSession.Recordings[1] with {Path=Path.Combine(temp,"random.mp4")}]},cpOptions);
    Check(!manual.DateEligible&&!mixed.DateEligible&&!manual.Segments[1].FadeOut&&!mixed.Segments[1].FadeOut,
        "manual and mixed filenames disable date fades, not opening/closing");
    bool pendingRejected=false;
    try { CompilePlan.Build(cpSession with {Recordings=[cpSession.Recordings[0] with {Plan=approved with {Decision=ReviewDecision.Pending}}]},cpOptions); }
    catch(InvalidOperationException){pendingRejected=true;}
    Check(pendingRejected,"compilation requires reviewed clips");
    var sampleJob=cp.Segments[0];
    var argsForEncode=DirectCompiler.EncodeArguments(cpOptions,sampleJob,"staged.mov",false);
    Check(argsForEncode.Contains("anullsrc=r=48000:cl=mono")&&argsForEncode.Contains("libx264")&&
        argsForEncode.Contains("pcm_s16le")&&argsForEncode.Contains("-n")&&argsForEncode.Any(x=>x.Contains("trim=end_frame="))&&
        DirectCompiler.JoinArguments(cpOptions,"concat.txt","compiled.mp4").Contains("copy"),"normalized encode, silent audio and stream-copy join");
    Check(DirectCompiler.Manifest(cp.Segments,CompileCodec.H264).Contains("file '000001.mov'")&&
        !DirectCompiler.Manifest(cp.Segments,CompileCodec.H264).Contains(aPath),"concat uses safe numeric stage names");
    var tail=DirectCompiler.ConstrainTail(cp.Segments[2],2.5,3,0,out var tailNote);
    Check(tail.End==2500&&tailNote is not null&&cp.Segments[2].End==3000,"non-video tail safely omitted without altering edit plan");
    bool markerRejected=false;
    try {DirectCompiler.ConstrainTail(cp.Segments[2] with {Plan=approvedFull with {Departure=2800}},2.5,3,0,out _);}
    catch(InvalidDataException){markerRejected=true;}
    Check(markerRejected,"explicit marker beyond available video is rejected");
    string existingMp4=Path.Combine(temp,"existing-output.mp4");File.WriteAllText(existingMp4,"sentinel");
    bool collisionRejected=false;
    try {DirectCompiler.ValidateDestination(existingMp4);}catch(IOException){collisionRejected=true;}
    Check(collisionRejected&&File.ReadAllText(existingMp4)=="sentinel","compiler rejects existing destination without overwrite");

    var exports=ExportPlan.Build(cpSession);
    Check(exports.Jobs.Length==3&&exports.Excluded==1&&exports.Jobs[0].Name=="2026-12-01_11-00-00-seg01.mp4"&&
        exports.Jobs[1].Name=="2026-12-01_11-00-00-seg02.mp4"&&exports.Jobs[2].Copy&&exports.Jobs[2].Name==Path.GetFileName(bPath),
        "individual export preserves names, splits, full copies and exclusions");
    Check(new ExportSettings().Rate(5100000)==5100000&&new ExportSettings(Quality:6,CustomMbps:"7.125").Rate(0)==7125000,
        "individual export bitrate selection");
    var exportArgs=IndividualExporter.EncodeArgs(exports.Jobs[0],"cut.mp4",false,6000000);
    Check(exportArgs.Contains("libx264")&&exportArgs.Contains("vfr")&&exportArgs.Contains("0:a:0?")&&exportArgs.Contains("-n"),
        "individual cut preserves source timing and optional audio");
    bool duplicateExport=false;
    try {ExportPlan.Build(cpSession with {Recordings=[cpSession.Recordings[1],cpSession.Recordings[1] with {Path=Path.Combine(temp,"other",Path.GetFileName(bPath))}]});}
    catch(IOException){duplicateExport=true;}
    Check(duplicateExport,"duplicate individual output names refused");
    string historyRoot=Path.Combine(temp,"history-check");string historyRun=Path.Combine(historyRoot,"20261226-210000-abcdef");Directory.CreateDirectory(historyRun);
    string historySession=Path.Combine(temp,"test.tce");
    File.WriteAllText(Path.Combine(historyRun,"session.txt"),historySession);
    File.WriteAllText(Path.Combine(historyRun,"settings.txt"),"test.mp4\n"+System.Text.Json.JsonSerializer.Serialize(cpOptions)+"\nDate note.");
    File.WriteAllText(Path.Combine(historyRun,"summary.txt"),"Status: SUCCESS\nOutput: test.mp4\nElapsed: 0:00:12\nOutput size: 0.050 GB");
    var attempts=CompilationHistory.Load(historyRoot);
    Check(attempts.Rows.Length==1&&attempts.Rows[0].Status=="SUCCESS"&&attempts.Rows[0].Encoder=="libx264"&&attempts.Skipped==0,"compile history reads dev10 logs");
    string legacyRoot=Path.Combine(temp,"legacy-history");string legacyLogs=Path.Combine(legacyRoot,"CompileLogs");
    string legacyRun=Path.Combine(legacyLogs,"test__20261225-210000");Directory.CreateDirectory(legacyRun);
    File.WriteAllText(Path.Combine(legacyRun,"settings.txt"),Path.Combine(temp,"legacy.mp4")+"\nav1_nvenc | 3 Mbps | workers 4 | fade ms 1000\nSession: "+historySession+"\nDecoder: CUDA (CPU fallback)\nStarted local: 20261225-210000");
    File.WriteAllText(Path.Combine(legacyRun,"summary.txt"),"Status: CANCELED\nElapsed: 0:00:02");
    string unrelated=Path.Combine(legacyLogs,"other__20261224-210000");Directory.CreateDirectory(unrelated);
    File.WriteAllText(Path.Combine(unrelated,"settings.txt"),"other.mp4\nh264_nvenc | 6 Mbps | workers 1\nSession: "+Path.Combine(temp,"other","test.tce"));
    File.WriteAllText(Path.Combine(unrelated,"summary.txt"),"Status: SUCCESS");
    var combined=CompilationHistory.Load(historyRoot,legacyLogs,legacyLogs);
    Check(combined.Rows.Length==3&&combined.Rows[0].Attempts==2&&combined.Rows[1].Attempts==2&&
        combined.Rows[1].Encoder=="av1_nvenc"&&combined.Rows[1].Rate=="3 Mbps"&&combined.Rows[1].Started=="2026-12-25 21:00:00"&&
        combined.Rows[2].Attempts==1,"legacy and v2 logs grouped by full pathname, not basename; newest first");
    var historyGroups=CompilationHistory.Group(combined.Rows);
    Check(historyGroups.Length==2&&historyGroups[0].Rows.Length==2&&historyGroups[0].Successes==1&&
        historyGroups[0].Canceled==1&&historyGroups[0].LastSuccessful?.Started=="2026-12-26 21:00:00"&&
        historyGroups[1].Rows.Length==1,"all sessions groups exact full path rather than basename");
    var canceledLatest=combined.Rows[1] with {Started="2026-12-27 12:00:00"};
    var groupedLatest=CompilationHistory.Group(new[]{combined.Rows[0],canceledLatest});
    Check(groupedLatest.Length==1&&groupedLatest[0].Latest.Status=="CANCELED"&&
        groupedLatest[0].LastSuccessful?.Status=="SUCCESS","group summary distinguishes latest canceled attempt from latest success");
    var unlinkedGroups=CompilationHistory.Group(new[]{combined.Rows[0] with {Session="(untitled)"},combined.Rows[1] with {Session="(untitled)"}});
    Check(unlinkedGroups.Length==2&&unlinkedGroups.All(g=>g.Rows.Length==1),"unlinked runs never merge into a fictitious session");
    string compileHist=Path.Combine(legacyRoot,"CompileHistory");Directory.CreateDirectory(compileHist);
    File.WriteAllBytes(Path.Combine(compileHist,"Compiled-test.tce"),EditorSessionCodec.Encode(cpSession));
    var sourceIndex=SourceHistory.Load(new[]{legacyRoot});
    Check(sourceIndex.Skipped==0&&sourceIndex.Matches(Path.Combine(temp,"other",Path.GetFileName(aPath)),fp)&&
        sourceIndex.Matches(Path.Combine(temp,"excluded.mp4"),fp)&&!sourceIndex.Matches(aPath,fp with {Bytes=fp.Bytes+1})&&
        !sourceIndex.Matches(aPath,fp with {FileTime=fp.FileTime+1}),"source history matches filename, size, timestamp including exclusions; rejects modified identity");
    string exportHist=Path.Combine(legacyRoot,"History");Directory.CreateDirectory(exportHist);
    var finalizedFixture=cpSession with {Recordings=[new(Path.Combine(temp,"finalized.mp4"),fp,approvedFull)],Render=cpSession.Render with {Completed=true}};
    File.WriteAllBytes(Path.Combine(exportHist,"Finalized-test.tce"),EditorSessionCodec.Encode(finalizedFixture));
    File.WriteAllText(Path.Combine(exportHist,"broken.tce"),"not a session");
    sourceIndex=SourceHistory.Load(new[]{legacyRoot});
    Check(sourceIndex.Skipped==1&&sourceIndex.Matches(Path.Combine(temp,"finalized.mp4"),fp),"finalization history and unreadable history handling");
    // Optional hardware-independent integration. Use absolute configured paths:
    // dotnet run --project TrailCam.Tests -- --compile-fixture <ffmpeg> <ffprobe>
    if(args.Length==3&&args[0]=="--compile-fixture")
    {
        var fixtureFfmpeg=args[1];var probe=args[2];string fixture=Path.Combine(temp,"compile-fixture");Directory.CreateDirectory(fixture);
        var first=Path.Combine(fixture,"2026-12-01_00-00-00.mp4");var second=Path.Combine(fixture,"2026-12-02_00-00-00.mp4");
        await ProcessRunner.CheckedAsync(fixtureFfmpeg,["-v","error","-n","-f","lavfi","-i","testsrc2=size=640x360:rate=30:duration=3","-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=3","-c:v","libx264","-threads","2","-c:a","aac","-shortest",first],default);
        await ProcessRunner.CheckedAsync(fixtureFfmpeg,["-v","error","-n","-f","lavfi","-i","testsrc2=size=640x480:rate=25:duration=3","-c:v","libx264","-threads","2",second],default);
        var actual=cpSession with {Recordings=[
            new(first,SourceFingerprint.Read(first)!.Value,approvedFull with {Arrival=200,Departure=1400,BufferSeconds=0}),
            new(second,SourceFingerprint.Read(second)!.Value,approvedFull with {Arrival=300,Departure=1600,BufferSeconds=0})]};
        string logs=Path.Combine(fixture,"CompileLogs");
        foreach(var codec in Enum.GetValues<CompileCodec>())
        {
            var opts=cpOptions with {Codec=codec,VerifyDecode=true,VerifyCuda=false};
            var actualPlan=CompilePlan.Build(actual,opts);
            var compiled=Path.Combine(fixture,codec+".mp4");
            var run=await DirectCompiler.RunAsync(actualPlan,opts,fixtureFfmpeg,probe,compiled,logs,null,null,default);
            Check(run.Success&&File.Exists(compiled)&&actual.Recordings.All(r=>r.Fingerprint.Matches(r.Path)),codec+" CPU direct compile plus decode verification: "+run.Report);
            var tags=await ProcessRunner.CheckedAsync(probe,["-v","error","-show_entries","format_tags=title,comment,encoder","-of","json",compiled],default);
            Check(tags.Stdout.Contains("Created by TrailCam Editor 2.0.0")&&tags.Stdout.Contains(codec.ToString())&&tags.Stdout.Contains("FFmpeg "),codec+" compiled metadata");
        }
        string exportFolder=Path.Combine(fixture,"Individual");Directory.CreateDirectory(exportFolder);
        var exportSession=actual with {Recordings=[actual.Recordings[0] with {Plan=approvedFull},actual.Recordings[1]]};
        var exportPlan=ExportPlan.Build(exportSession);
        var individual=await IndividualExporter.RunAsync(exportPlan,new ExportSettings(false,2,2),fixtureFfmpeg,probe,exportFolder,Path.Combine(fixture,"ExportLogs"),null,null,default);
        Check(individual.Success&&File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(Path.Combine(exportFolder,Path.GetFileName(first))))&&
            File.Exists(Path.Combine(exportFolder,exportPlan.Jobs[1].Name)), "individual CPU export copies full source and verifies trimmed silent clip: "+individual.Report);
        var canceledOutput=Path.Combine(fixture,"canceled.mp4");
        using var cancelCompile=new CancellationTokenSource();cancelCompile.Cancel();
        var canceledRun=await DirectCompiler.RunAsync(CompilePlan.Build(actual,cpOptions),cpOptions,fixtureFfmpeg,probe,canceledOutput,logs,null,null,cancelCompile.Token);
        Check(canceledRun.Canceled&&!File.Exists(canceledOutput),"canceled compile never publishes");
        // Cancel after staging is created, not just before starting.
        using var stagedCancel=new CancellationTokenSource();
        var stagedRun=await DirectCompiler.RunAsync(CompilePlan.Build(actual,cpOptions),cpOptions,fixtureFfmpeg,probe,canceledOutput,logs,null,
            new InlineProgress<CompileProgress>(p=>{if(p.Phase==1)stagedCancel.Cancel();}),stagedCancel.Token);
        Check(stagedRun.Canceled&&!File.Exists(canceledOutput)&&!Directory.EnumerateDirectories(fixture,".TCE-compile-*").Any(),"cancel during encoding leaves no published output or staging");
        string canceledExport=Path.Combine(fixture,"CanceledExport");Directory.CreateDirectory(canceledExport);
        using var exportCancel=new CancellationTokenSource();
        var canceledIndividual=await IndividualExporter.RunAsync(exportPlan,new ExportSettings(false,2,2),fixtureFfmpeg,probe,canceledExport,Path.Combine(fixture,"ExportLogs"),null,
            new InlineProgress<CompileProgress>(p=>{if(p.Phase==1)exportCancel.Cancel();}),exportCancel.Token);
        Check(canceledIndividual.Canceled&&!Directory.EnumerateFileSystemEntries(canceledExport).Any(),"cancel during individual export leaves no output or staging");

    }
    var recs = Recording.Build(new[] { Path.Combine(temp, "b.mp4"), Path.Combine(temp, "a.MP4"),
        Path.Combine(temp, "b.mp4"), Path.Combine(temp, "sub", "b.mp4"), Path.Combine(temp, "x.avi") });
    Check(recs.Count == 3 && recs[0].Name == "a.MP4" && recs[2].Number == 3, "recording queue order, deduplication and MP4 filter");
    Check(PlaybackMath.FrameMilliseconds(25) == 40 && PlaybackMath.FrameMilliseconds(30) == 33 &&
        PlaybackMath.FrameMilliseconds(float.NaN) == 33 && PlaybackMath.Clamp(900, 800) == 800 &&
        PlaybackMath.Clamp(-1, 800) == 0, "playback timing bounds and frame rates");
    var frameClock = new FrameStepClock();
    Check(!frameClock.IsActive && frameClock.Observe(321, 25047) == 321, "frame clock initially follows VLC");
    Check(frameClock.Advance(321, 30, 25047) == 354 &&
        frameClock.Observe(321, 25047) == 354 &&
        frameClock.Advance(321, 30, 25047) == 388 &&
        frameClock.Advance(321, 30, 25047) == 421, "native steps accumulate fractions while VLC clock is stale");
    for (int i = 3; i < 30; i++) frameClock.Advance(321, 30, 25047);
    Check(frameClock.Observe(321, 25047) == 1321, "30 native steps advance exactly one nominal second");
    Check(frameClock.Observe(1400, 25047) == 1400 &&
        frameClock.Observe(321, 25047) == 1400 &&
        frameClock.Advance(321, 25, 25047) == 1440, "newer VLC time may reanchor but stale reports never rewind");
    frameClock.Reset();
    Check(!frameClock.IsActive && frameClock.Observe(572, 25047) == 572 &&
        frameClock.Advance(572, 25, 25047) == 612 &&
        frameClock.Advance(572, 25, 25047) == 652, "seek or reset restores new anchor; 25 fps increments 40ms");
    frameClock.Reset();
    Check(frameClock.Advance(25030, 25, 25047) == 25047 &&
        frameClock.Advance(25030, 25, 25047) == 25047, "native step clock bounded by clip duration");
    frameClock.Reset();
    Check(frameClock.Advance(0, float.NaN, 25047) == 33 &&
        frameClock.Advance(0, float.NaN, 25047) == 67, "unknown frame rate uses nominal 30 fps fallback");
    frameClock.Reset();
    var timestampIndex = FrameTimestampIndex.Parse("""
        {"frames":[{"best_effort_timestamp_time":"2.000"},{"best_effort_timestamp_time":"2.033333"},
        {"best_effort_timestamp_time":"2.066667"},{"best_effort_timestamp_time":"2.106667"}],
        "format":{"start_time":"2.000"}}
        """);
    Check(timestampIndex.Count == 4 && timestampIndex.Position(0) == 0 &&
        timestampIndex.Position(1) == 33 && timestampIndex.Position(2) == 67 &&
        timestampIndex.Position(3) == 107, "decoded timestamps preserve variable intervals and normalize start");
    Check(timestampIndex.Nearest(70) == 2 && timestampIndex.Step(2, -1) == 1 &&
        timestampIndex.Step(1, 1) == 2 && timestampIndex.Step(0, -1) == 0 &&
        timestampIndex.Step(3, 1) == 3, "frame index targets previous and next ordinals with boundary guards");
    var fixed25 = FrameTimestampIndex.Parse("""
        {"frames":[{"best_effort_timestamp_time":"0.000"},{"best_effort_timestamp_time":"0.040"},
        {"best_effort_timestamp_time":"0.080"}]}
        """);
    Check(fixed25.Nearest(79) == 2 && fixed25.Position(fixed25.Step(2, -1)) == 40 &&
        fixed25.Position(fixed25.Step(1, -1)) == 0, "25 fps reverse timestamps and nearest estimated anchor");
    bool invalidFrames = false;
    try { FrameTimestampIndex.Parse("""{"frames":[{"best_effort_timestamp_time":"N/A"}]}"""); }
    catch (InvalidDataException) { invalidFrames = true; }
    Check(invalidFrames, "invalid frame timestamps rejected rather than fabricated");
    Check(QueueMath.CenteredTop(0, 68, 47) == 0 &&
        QueueMath.CenteredTop(23, 68, 47) == 0 &&
        QueueMath.CenteredTop(24, 68, 47) == 1 &&
        QueueMath.CenteredTop(40, 68, 47) == 17 &&
        QueueMath.CenteredTop(67, 68, 47) == 21 &&
        QueueMath.CenteredTop(5, 8, 47) == 0 &&
        QueueMath.CenteredTop(-1, 0, 0) == 0, "queue centering, top/bottom bounds and short queue");
    Check(ScrubMath.FinalTarget(25000, 25000) == 24999 &&
        ScrubMath.LiveTarget(25000, 25000) == 24750 &&
        ScrubMath.LiveTarget(12000, 25000) == 12000 &&
        ScrubMath.FinalTarget(-1, 25000) == 0 &&
        ScrubMath.LiveTarget(100, 100) == 0, "live/final scrub targets and EOF guard");
    EditPlan Mark(EditPlan plan, EditAction action, long value = 0)
    {
        if (!plan.TryEdit(action, value, out var next, out var error)) throw new Exception(error);
        return next;
    }
    var initialPlan = new EditPlan { Length = 25000 };
    Check(initialPlan.Segments().SequenceEqual(new[] { new EditInterval(0,25000) }), "unedited clip keeps all footage");
    var trimmed = Mark(Mark(initialPlan, EditAction.Arrival, 5000), EditAction.Departure, 21000);
    Check(trimmed.Segments().SequenceEqual(new[] { new EditInterval(3000,23000) }), "arrival and departure buffer");
    var pending = Mark(trimmed, EditAction.GapStart, 8000);
    Check(pending.PendingGap == 8000 && pending.Segments().SequenceEqual(trimmed.Segments()), "unfinished gap makes no cut");
    Check(pending.PendingPreview(12000).SequenceEqual(new[] { new EditInterval(8000,12000) })
        && pending.PendingPreview(7000).Count == 0 && pending.PendingPreview(8000).Count == 0,
        "unfinished gap follows playhead and collapses before start");
    Check(pending.PendingPreview(30000).SequenceEqual(new[] { new EditInterval(8000,23000) })
        && pending.Segments().SequenceEqual(trimmed.Segments()), "preview clipped to retained footage, plan unchanged");
    var split = Mark(pending, EditAction.GapEnd, 16000);
    Check(split.Segments().SequenceEqual(new[] { new EditInterval(3000,10000), new EditInterval(14000,23000) })
        && split.ActiveGap == 0 && split.PendingGap is null, "gap buffer and split");
    Check(split.PendingPreview(20000).Count == 0, "committed gap clears preview");
    var dev07aPreview = Mark(Mark(split, EditAction.NewGap), EditAction.GapStart, 9000);
    Check(dev07aPreview.PendingPreview(20000).SequenceEqual(new[] { new EditInterval(9000,10000), new EditInterval(14000,20000) }),
        "pending overlay preserves existing omitted intervals");
    var overlap = Mark(Mark(Mark(split, EditAction.NewGap), EditAction.GapStart, 11000), EditAction.GapEnd, 20000);
    Check(overlap.Segments().SequenceEqual(new[] { new EditInterval(3000,10000), new EditInterval(18000,23000) }), "overlapping gaps merged");
    Check(overlap.TrySelectGap(0, out var selectedGap) && selectedGap.ActiveGap == 0, "select existing gap");
    var removed = Mark(selectedGap, EditAction.RemoveGap);
    Check(removed.Gaps.Length == 1 && removed.Segments().SequenceEqual(new[] { new EditInterval(3000,13000), new EditInterval(18000,23000) }), "remove selected gap");
    var noBuffer = Mark(split, EditAction.Buffer, 0);
    Check(noBuffer.Segments().SequenceEqual(new[] { new EditInterval(5000,8000), new EditInterval(16000,21000) })
        && noBuffer.Gaps.SequenceEqual(split.Gaps), "changing buffer preserves raw marks");
    Check(!split.TryEdit(EditAction.GapEnd, 7000, out var rejected, out _) && rejected == split, "invalid gap preserves original");
    Check(!noBuffer.TryEdit(EditAction.Arrival, 24000, out rejected, out _) && rejected == noBuffer, "empty plan rejected");
    var resetPlan = Mark(split, EditAction.Reset);
    Check(!resetPlan.HasMarks && resetPlan.BufferSeconds == 2 && resetPlan.Segments().Single().Length == 25000, "reset keeps buffer");
    var edits = new EditHistory();
    var historyEntry = new PlanEdit("a.mp4", "Mark Arrival", 5000, initialPlan, trimmed);
    edits.Push(historyEntry); edits.Commit(false);
    Check(edits.Peek(false) is null && edits.Peek(true) == historyEntry, "undo exposes redo");
    edits.Commit(true);
    Check(edits.Peek(false) == historyEntry && edits.Peek(true) is null, "redo restores undo");
    edits.Commit(false); edits.Push(historyEntry with { Action = "Branch" });
    Check(edits.Peek(true) is null && edits.Peek(false)?.Action == "Branch", "new edit discards redo");
    for (int i = 0; i < 110; i++) edits.Push(historyEntry with { Position = i });
    int undoCount = 0;
    while (edits.Peek(false) is not null) { edits.Commit(false); undoCount++; }
    Check(undoCount == EditHistory.Limit, "history retains 100 most recent operations");
    // Review decisions, order, reports and the shared history stay independent of the UI.
    Check(initialPlan.TryReview(ReviewDecision.Approved, out var dev08Full, out _) && dev08Full.Kind == ReviewKind.Full, "accept entire recording");
    Check(trimmed.TryReview(ReviewDecision.Approved, out var dev08Trim, out _) && dev08Trim.Kind == ReviewKind.Trimmed, "accept trimmed recording");
    Check(split.TryReview(ReviewDecision.Approved, out var dev08Split, out _) && dev08Split.Kind == ReviewKind.Split, "accept split recording");
    Check(!pending.TryReview(ReviewDecision.Approved, out var dev08Rejected, out _) && dev08Rejected == pending, "reject unfinished gap approval");
    Check(pending.TryReview(ReviewDecision.Excluded, out var dev08Excluded, out _) && dev08Excluded.Kind == ReviewKind.Excluded &&
        dev08Excluded.PendingGap == pending.PendingGap, "exclude keeps draft marks");
    Check(dev08Excluded.TryReview(ReviewDecision.Pending, out var dev08Reopened, out _) && dev08Reopened.Decision == ReviewDecision.Pending &&
        dev08Reopened.PendingGap == pending.PendingGap, "reopen keeps draft marks");
    Check(Mark(dev08Full, EditAction.Arrival, 5000).Decision == ReviewDecision.Pending &&
        Mark(dev08Full, EditAction.Reset).Decision == ReviewDecision.Pending, "editing or resetting accepted recording requires review");
    string[] dev08Paths = { "a.mp4", "b.mp4", "c.mp4", "d.mp4", "e.mp4", "f.mp4" };
    var dev08Plans = new Dictionary<string, EditPlan>(ReviewQueue.Paths)
    {
        ["a.mp4"] = dev08Full, ["b.mp4"] = dev08Trim, ["c.mp4"] = dev08Split, ["d.mp4"] = dev08Excluded,
        ["e.mp4"] = trimmed
    };
    var dev08Stats = BatchStatistics.Calculate(dev08Paths, dev08Plans);
    Check(dev08Stats.Total == 6 && dev08Stats.Known == 5 && dev08Stats.Reviewed == 4 && dev08Stats.Pending == 2 &&
        dev08Stats.Full == 1 && dev08Stats.Trimmed == 1 && dev08Stats.Split == 1 && dev08Stats.Excluded == 1 &&
        dev08Stats.Kept == 61000 && dev08Stats.Omitted == 39000 && dev08Stats.Original == 125000 &&
        dev08Stats.Segments == 4, "review statistics exclude pending drafts and excluded clips from retained runtime");
    string dev08Csv = BatchStatistics.Csv(dev08Paths, dev08Plans, "out", new Dictionary<string,long> { ["a.mp4"] = 1024 }, 100);
    Check(dev08Csv.Contains("\"1\",\"a.mp4\",\"1024\",\"25000\",\"Full\",\"2000\",\"25000\",\"0\"") &&
        dev08Csv.Contains("\"5\",\"e.mp4\",\"\",\"25000\",\"Pending\",\"2000\",\"\",\"\"") &&
        dev08Csv.Contains("\"4\",\"d.mp4\",\"\",\"25000\",\"Excluded\",\"2000\",\"0\",\"25000\""), "CSV reviewed/pending/excluded fields");
    string[] dev08Queue = { "a", "b", "c", "d" };
    Check(ReviewQueue.Sort(dev08Queue, QueueOrder.NameDown).SequenceEqual(new[] { "d", "c", "b", "a" }), "descending filename order");
    Check(ReviewQueue.Move(dev08Queue, new[] { "b", "d" }, false).SequenceEqual(new[] { "b", "a", "d", "c" }) &&
        ReviewQueue.Move(dev08Queue, new[] { "b", "d" }, true).SequenceEqual(new[] { "a", "c", "b", "d" }), "multi-select manual up/down preserves relative order");
    Check(ReviewQueue.Drop(dev08Queue, new[] { "b", "d" }, 0).SequenceEqual(new[] { "b", "d", "a", "c" }), "multi-select drag reorder");
    Check(ReviewQueue.Sort(dev08Queue, QueueOrder.Date, p => new DateTime(2026, 1, 5 - (p[0]-'a'))).SequenceEqual(new[] { "d", "c", "b", "a" }), "date sort independent of name");
    using (var dev08Movie = new MemoryStream(Convert.FromHexString("0000000C6D64617400000000000000186D6F6F76000000106D7668640000000000000001")))
        Check(ReviewQueue.MovieCreationTime(dev08Movie) == new DateTime(1904,1,1,0,0,1,DateTimeKind.Utc), "MP4 v0 creation header with skipped mdat");
    using (var dev08Movie = new MemoryStream(Convert.FromHexString("000000016D6F6F760000000000000024000000146D766864010000000000000100000001")))
        Check(ReviewQueue.MovieCreationTime(dev08Movie) == new DateTime(1904,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(4294967297), "MP4 v1 creation header and extended box");
    using (var dev08Movie = new MemoryStream(Convert.FromHexString("FFFFFFFF6D6F6F76")))
        Check(ReviewQueue.MovieCreationTime(dev08Movie) is null, "malformed MP4 bounds");
    var dev08Before = new QueueSnapshot(dev08Queue, QueueOrder.Manual, "b", new[] { "b", "d" });
    var dev08QueueEdit = new QueueEdit("Remove recordings", dev08Before, dev08Before with { Paths = new[] { "a", "c" } },
        new Dictionary<string, EditPlan> { ["b"] = dev08Full });
    var dev08History = new EditHistory();
    dev08History.Push(historyEntry); dev08History.Push(dev08QueueEdit);
    Check(dev08History.Peek(false) == dev08QueueEdit, "queue edits share the history");
    dev08History.Commit(false);
    Check(dev08History.Peek(false) == historyEntry && dev08History.Peek(true) == dev08QueueEdit, "mixed history undo order");
    var editorStore = new SettingsStore(Path.Combine(temp, "editor", "settings.json"));
    var editorPrefs = new EditorPreferences
    {
        VlcFolder = "vlc", QueueWidth = 398, Muted = true,
        RecentSessions = ["older.tce", "latest.tce"],
        Compilation = new CompileSettings { VerifyDecode = true, VerifyCuda = false, Workers = 2 }
    };
    editorStore.Save(new AppSettings { Editor = editorPrefs });
    var editorLoad = editorStore.Load();
    var reloadedEditor = editorLoad.Settings.Editor;
    // Records compare array fields by reference, not by sequence contents.
    // Separately verify the serialized array and compare every other record field.
    Check(editorLoad.Warning is null && reloadedEditor is not null &&
          reloadedEditor.RecentSessions.SequenceEqual(editorPrefs.RecentSessions) &&
          (reloadedEditor with { RecentSessions = editorPrefs.RecentSessions }) == editorPrefs,
          "editor preferences round trip");
    string file = Path.Combine(temp, "preferences", "settings.json");
    var store = new SettingsStore(file);
    Check(store.Load() is { Settings.DarkMode: true, Warning: null }, "defaults without existing settings");
    store.Save(new AppSettings { DarkMode = false });
    Check(store.Load() is { Settings.DarkMode: false, Warning: null }, "theme persisted");
    store.Save(new AppSettings { DarkMode = true });
    Check(store.Load().Settings.DarkMode, "atomic replacement");
    Check(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.bak").Length == 1, "previous settings retained");
    Check(store.Load().Settings.Window is null, "dev01 settings compatible");
    var placement = new WindowPlacement(-900, 120, 1000, 750, true);
    store.Save(store.Load().Settings with { Window = placement });
    Check(store.Load().Settings.Window == placement, "window placement and maximized state round trip");
    store.Save(store.Load().Settings with { DarkMode = false });
    Check(store.Load().Settings.Window == placement && !store.Load().Settings.DarkMode, "theme save preserves placement");
    Check(placement.IsValid && !(placement with { Width = double.NaN }).IsValid &&
        !(placement with { Height = -1 }).IsValid, "geometry validation");
    File.WriteAllText(file, "not json");
    Check(store.Load().Warning is not null && File.ReadAllText(file) == "not json", "invalid settings preserved");

    string app = Path.Combine(temp, "App"); Directory.CreateDirectory(app);
    string ff = Path.Combine(app, "Tools", "FFmpeg"); Directory.CreateDirectory(ff);
    File.WriteAllText(Path.Combine(ff, "ffmpeg.exe"), "");
    File.WriteAllText(Path.Combine(ff, "ffprobe.exe"), "");
    string tess = Path.Combine(app, "Tools", "Tesseract"); Directory.CreateDirectory(tess);
    File.WriteAllText(Path.Combine(tess, "tesseract.exe"), "");
    string vlc = Path.Combine(app, "Tools", "VLC"); Directory.CreateDirectory(vlc);
    File.WriteAllText(Path.Combine(vlc, "libvlc.dll"), "");
    var tco = DependencyLocator.Discover(AppKind.Organizer, app, "", null);
    Check(tco.Count == 2 && tco.All(x => x.Located), "TCO dependency inventory");
    var tce = DependencyLocator.Discover(AppKind.Editor, app, "", null);
    Check(tce.Count == 3 && tce[0].Located && tce[1].Located && !tce[2].Located, "partial VLC rejected");
    File.WriteAllText(Path.Combine(vlc, "libvlccore.dll"), "");
    Directory.CreateDirectory(Path.Combine(vlc, "plugins"));
    Check(DependencyLocator.Discover(AppKind.Editor, app, "", null).All(x => x.Located), "complete VLC tree detected");
    string suiteRoot=Path.Combine(temp,"InstalledSuite");
    string suiteApp=Path.Combine(suiteRoot,"TrailCam Editor");
    string bundleBin=Path.Combine(suiteRoot,"Tools","FFmpeg","bin");Directory.CreateDirectory(bundleBin);
    File.WriteAllText(Path.Combine(bundleBin,"ffmpeg.exe"),"");
    File.WriteAllText(Path.Combine(bundleBin,"ffprobe.exe"),"");
    string competing=Path.Combine(suiteApp,"Tools","FFmpeg");Directory.CreateDirectory(competing);
    File.WriteAllText(Path.Combine(competing,"ffmpeg.exe"),"");
    var suiteTools=DependencyLocator.Discover(AppKind.Editor,suiteApp,competing,null);
    Check(suiteTools[0].Location==Path.Combine(bundleBin,"ffmpeg.exe")&&suiteTools[1].Location==Path.Combine(bundleBin,"ffprobe.exe"),"shared Tools bin takes precedence over app-local and PATH");
    Check(DependencyLocator.ProbeFor(Path.Combine(bundleBin,"ffmpeg.exe"),"fallback")==Path.Combine(bundleBin,"ffprobe.exe"),"auto FFprobe pairs with selected FFmpeg");
    string localData=Path.Combine(tess,"tessdata");Directory.CreateDirectory(localData);
    File.WriteAllText(Path.Combine(localData,"eng.traineddata"),"fixture");
    Check(OcrEngine.WithLocalTessdata(Path.Combine(tess,"tesseract.exe"),new[]{"--list-langs"}).SequenceEqual(new[]{"--list-langs","--tessdata-dir",localData}),"colocated English language data selected");
    Check(SettingsStore.For(AppKind.Organizer).PathName != SettingsStore.For(AppKind.Editor).PathName, "isolated settings");
    var crop = new CropRegion();
    Check(crop.Filter() == "crop=720:75:980:1000,format=gray,lut=y='if(gt(val,180),0,255)'", "legacy FFmpeg filter");
    Check(!new CropRegion(-1, 0, 720, 75, 180).IsValid && !new CropRegion(0, 0, 720, 75, 256).IsValid, "invalid crop rejected");
    var frame = OcrEngine.FrameArguments("C:\\my clips\\a.mp4", "frame.png", crop);
    Check(frame.SequenceEqual(new[] { "-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-i", "C:\\my clips\\a.mp4", "-vf", crop.Filter(), "-frames:v", "1", "frame.png" }), "legacy FFmpeg arguments");
    Check(OcrEngine.TesseractArguments("frame.png").SequenceEqual(new[] { "frame.png", "stdout", "-l", "eng", "--psm", "7", "-c", "tessedit_char_whitelist=0123456789/: " }), "legacy Tesseract arguments");
    var parsed = TimestampParser.Parse(" 2024/02/29 07 : 05: 03\r\n");
    Check(parsed.Ok && parsed.Timestamp == "2024/02/29 07:05:03" && parsed.ProposedName == "2024-02-29_07-05-03.mp4", "leap date and whitespace");
    Check(TimestampParser.Parse("2026/12/2501:02:03").Ok, "no space between date and time");
    Check(!TimestampParser.Parse("2026/02/29 01:02:03").Ok, "invalid leap date");
    Check(!TimestampParser.Parse("2026/12/25 24:00:00").Ok, "reject hour 24");
    Check(!TimestampParser.Parse("2026/12/25 23:60:00").Ok, "reject minute 60");
    Check(!TimestampParser.Parse("2026/12/25 23:59:60").Ok, "reject second 60");
    Check(TimestampParser.Parse("2026/12/25 00:00:00").Ok && TimestampParser.Parse("2026/12/25 23:59:59").Ok, "valid clock boundaries");
    Check(!TimestampParser.Parse("12/25/2026 24:00:00", "MM/dd/yyyy HH:mm:ss").Ok &&
          !TimestampParser.Parse("12/25/2026 23:60:00", "MM/dd/yyyy HH:mm:ss").Ok &&
          !TimestampParser.Parse("12/25/2026 23:59:60", "MM/dd/yyyy HH:mm:ss").Ok,
          "custom 24-hour format rejects invalid clock values");
    Check(!TimestampParser.Parse("25.12.2026 12:59:60 PM", "dd.MM.yyyy hh:mm:ss tt").Ok &&
          !TimestampParser.Parse("25.12.2026 13:00:00 PM", "dd.MM.yyyy hh:mm:ss tt").Ok,
          "custom 12-hour format rejects invalid clock values");
    Check(!TimestampParser.Parse("0000/12/25 01:02:03").Ok && !TimestampParser.Parse("2026/13/01 01:00:00").Ok, "invalid year/month");
    Check(!TimestampParser.Parse("2026-12-25 01:02:03").Ok && !TimestampParser.Parse("prefix 2026/12/25 01:02:03").Ok, "no guessing alternate formats");
    string videos = Path.Combine(temp, "videos");
    Directory.CreateDirectory(videos);
    string nested = Path.Combine(videos, "sub");
    Directory.CreateDirectory(nested);
    File.WriteAllText(Path.Combine(videos, "a.MP4"), "original A");
    File.WriteAllText(Path.Combine(videos, "b.mp4"), "original B");
    File.WriteAllText(Path.Combine(nested, "c.mp4"), "original C");
    File.WriteAllText(Path.Combine(nested, "ignore.txt"), "ignore");
    Check(BatchScanner.FindFiles(videos, false, default).Length == 2 &&
          BatchScanner.FindFiles(videos, true, default).Length == 3, "recursive case-insensitive MP4 discovery");
    var scanOptions = new OrganizerPreferences { Source = videos, Workers = 2, Recursive = true, Crop = crop };
    var fake = await BatchScanner.ScanAsync(scanOptions, null, default, async (path, token) =>
    {
        await Task.Delay(10, token);
        return Path.GetFileName(path) switch
        {
            "a.MP4" => TimestampParser.Parse("2026/12/25 12:00:00"),
            "b.mp4" => TimestampParser.Parse("2026/12/25 01:00:00"),
            _ => OcrResult.Failed("bad, \"value\"")
        };
    });
    Check(fake.Total == 3 && fake.Rows.Count == 3 && !fake.Cancelled &&
          fake.Rows[0].FileName == "b.mp4" && fake.Rows[2].Status == "FAILED", "batch result order and failure");
    Check(File.ReadAllText(Path.Combine(videos, "a.MP4")) == "original A", "original recordings unchanged");
    using var abort = new CancellationTokenSource();
    var partial = await BatchScanner.ScanAsync(scanOptions with { Workers = 1 }, null, abort.Token, (path, token) =>
    {
        abort.Cancel();
        return Task.FromResult(parsed);
    });
    Check(partial.Cancelled && partial.Rows.Count == 1 && partial.Total == 3, "cancellation preserves completed row");
    string csv = Path.Combine(temp, "results.csv");
    ScanCsv.Write(csv, fake.Rows);
    var bytes = File.ReadAllBytes(csv);
    var csvText = File.ReadAllText(csv);
    Check(bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) && csvText.StartsWith("OriginalPath,DetectedTimestamp,ProposedName,Status,Error,TimestampSource,RawTimestamp,Note,DuplicateProposedName\r\n"), "legacy CSV header and BOM");
    Check(csvText.Contains("\"bad, \"\"value\"\"\""), "CSV quoting");
    Check(new OrganizerPreferences().AutoScroll, "auto-scroll defaults on for legacy settings");
    var savedOptions = scanOptions with { AutoScroll = false };
    store.Save(new AppSettings { Organizer = savedOptions });
    var reloadedOptions = store.Load().Settings.Organizer;
    Check(reloadedOptions is not null && (reloadedOptions with { Profiles = savedOptions.Profiles }) == savedOptions &&
          reloadedOptions.Profiles.SequenceEqual(savedOptions.Profiles), "OCR preferences and auto-scroll round trip");

    string executable = Environment.ProcessPath ?? throw new IOException("Test executable path unavailable");
    string[] ChildArgs(params string[] a) => Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
        ? [Assembly.GetExecutingAssembly().Location, .. a] : a;
    var child = await ProcessRunner.RunAsync(executable, ChildArgs("--child-output", "a path with spaces"), default, TimeSpan.FromSeconds(10));
    Check(child.ExitCode == 7 && child.Stdout.Trim() == "a path with spaces" && child.Stderr.Trim() == "child error", "separate streams, arguments and exit code");
    using var cancelChild = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
    bool cancelled = false;
    try { await ProcessRunner.RunAsync(executable, ChildArgs("--child-wait"), cancelChild.Token, TimeSpan.FromSeconds(10)); }
    catch (OperationCanceledException) when (cancelChild.IsCancellationRequested) { cancelled = true; }
    Check(cancelled, "external process cancellation");
    Check(TimestampParser.Parse("12/25/2026 07:08:09", "MM/dd/yyyy HH:mm:ss").Timestamp == "2026/12/25 07:08:09", "custom US date format");
    Check(TimestampParser.Parse("25.12.2026 11:59:59 PM", "dd.MM.yyyy hh:mm:ss tt").Timestamp == "2026/12/25 23:59:59", "custom 12-hour format");
    Check(!TimestampParser.ValidFormat("HH:mm:ss") && !TimestampParser.ValidFormat("yyyy/MM/dd hh:mm:ss"), "incomplete formats rejected");
    Check(TimestampParser.Parse("2024/02/29 07 : 05: 03", TimestampParser.DefaultFormat) ==
          TimestampParser.Parse("2024/02/29 07 : 05: 03"), "legacy format uses unchanged parser");
    string meta = """{"format":{"tags":{"creation_time":"2026-12-25T01:02:03.000000Z"}},"streams":[{"tags":{"creation_time":"2020-01-01T00:00:00Z"}}]}""";
    Check(MetadataTimestamp.Parse(meta, MetadataZone.Utc, 0).Timestamp == "2026/12/25 01:02:03", "container metadata precedence");
    Check(MetadataTimestamp.Parse(meta, MetadataZone.FixedOffset, -300).Timestamp == "2026/12/24 20:02:03", "metadata fixed offset crosses midnight");
    var fakeLocal = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");
    Check(MetadataTimestamp.Parse(meta, MetadataZone.Local, 0, fakeLocal).Timestamp == "2026/12/25 03:02:03", "metadata local timezone");
    Check(!MetadataTimestamp.Parse("{}", MetadataZone.Utc, 0).Ok, "missing metadata not guessed");
    Check(MetadataTimestamp.Parse("""{"streams":[{"index":0,"codec_type":"video","tags":{"creation_time":"2026-12-25T01:02:03+02:00"}}]}""",
          MetadataZone.Utc, 0).Timestamp == "2026/12/24 23:02:03", "stream fallback with explicit offset");
    var profile = new CameraProfile("Alternate", new CropRegion(10,20,300,40,150), TimestampSource.EmbeddedCreationTime,
          "yyyy-MM-dd HH:mm:ss", MetadataZone.FixedOffset, 120);
    var profiled = profile.Apply(savedOptions) with { Profiles = [profile] };
    store.Save(new AppSettings { Organizer = profiled });
    var loadedProfile = store.Load().Settings.Organizer!;
    Check(loadedProfile.ActiveProfile == "Alternate" && loadedProfile.Crop == profile.Crop &&
          loadedProfile.TimestampSource == TimestampSource.EmbeddedCreationTime && loadedProfile.Profiles.Single() == profile,
          "camera profile settings round trip");
    Check(CameraProfile.MatchingName(loadedProfile, loadedProfile.ActiveProfile) == "Alternate",
          "persisted profile retains its active name");
    Check(CameraProfile.MatchingName(loadedProfile, "alternate") == "Alternate",
          "profile name canonicalized on reload");
    var editedProfile = loadedProfile with { Crop = loadedProfile.Crop with { X = 9 } };
    Check(CameraProfile.MatchingName(editedProfile, editedProfile.ActiveProfile) == "",
          "unsaved crop change identified as custom");
    Check(CameraProfile.MatchingName(loadedProfile, "") == "",
          "custom label remains custom without explicit selection");
    var selected = profile.Apply(editedProfile);
    store.Save(new AppSettings { Organizer = selected });
    var selectedAfterRestart = store.Load().Settings.Organizer!;
    Check(CameraProfile.MatchingName(selectedAfterRestart, selectedAfterRestart.ActiveProfile) == profile.Name &&
          selectedAfterRestart.Crop == profile.Crop,
          "explicit profile selection restores saved crop and persists through restart");
    Check(CropGeometry.Drag(new(10,20,100,50,180), CropHandle.Move, 0,0,2000,-100,1920,1080) ==
          new CropRegion(1820,0,100,50,180), "crop movement clamped to frame");
    Check(CropGeometry.Drag(new(10,20,100,50,180), CropHandle.TopLeft, 10,20,20,30,1920,1080) ==
          new CropRegion(20,30,90,40,180), "top-left handle keeps opposite corner");
    Check(CropGeometry.Drag(new(0,0,10,10,180), CropHandle.New, 100,80,20,10,1920,1080) ==
          new CropRegion(20,10,80,70,180), "new reverse-direction crop");
    var settingsPlacement = new WindowPlacement(150, 120, 1150, 850, false);
    store.Save(new AppSettings { Window = placement, OrganizerSettingsWindow = settingsPlacement, Organizer = profiled });
    var placed = store.Load().Settings;
    Check(placed.Window == placement && placed.OrganizerSettingsWindow == settingsPlacement, "independent Settings dialog geometry round trip");
    store.Save(placed with { OrganizerSettingsWindow = settingsPlacement with { Maximized = true } });
    var afterGeometrySave = store.Load().Settings;
    Check(afterGeometrySave.Window == placement && afterGeometrySave.OrganizerSettingsWindow?.Maximized == true &&
          afterGeometrySave.Organizer?.ActiveProfile == profiled.ActiveProfile && afterGeometrySave.Organizer?.Crop == profiled.Crop,
          "geometry-only save preserves main window and profile");
    Check(TimestampParser.Parse("1/3/2026 9 : 5:7 pm", "M/d/yyyy h:m:s tt").Timestamp == "2026/01/03 21:05:07", "variable-width OCR and colon spaces");
    Check(TimestampParser.Parse("2026-12-25T01:02:03", "yyyy-MM-ddTHH:mm:ss").Ok &&
          !TimestampParser.ValidFormat("yyyyMd HH:mm:ss"), "literal T and variable adjacency");
    string wallOnly = """{"format":{"tags":{"creation_time":"2026-12-25T01:02:03"}}}""";
    Check(MetadataTimestamp.Parse(wallOnly, MetadataZone.AsStored, 0).Timestamp == "2026/12/25 01:02:03" &&
          !MetadataTimestamp.Parse(wallOnly, MetadataZone.Local, 0).Ok, "unknown timezone only permitted as stored");
    string alternateTags = """{"streams":[{"index":0,"codec_type":"audio","tags":{"creation_time":"2026-12-25T01:02:03Z"}},{"index":1,"codec_type":"video","tags":{"creation_time":"2026-12-25T05:00:00+0200"}}]}""";
    var alt = MetadataTimestamp.Parse(alternateTags, MetadataZone.Utc, 0);
    Check(alt.Timestamp == "2026/12/25 03:00:00" && alt.Source == "Embedded: video stream 1" &&
          alt.Note.Contains("differ"), "video precedes audio; discrepancies reported");
    Check(!MetadataTimestamp.Parse("""{"format":{"tags":{"creation_time":"bad"}},"streams":[{"index":1,"codec_type":"video","tags":{"creation_time":"2026-12-25T01:02:03Z"}}]}""", MetadataZone.Utc, 0).Ok,
          "invalid preferred tag not silently replaced");
    Check(TimestampSources.UsesOcr(TimestampSource.EmbeddedThenOcr) && TimestampSources.UsesMetadata(TimestampSource.EmbeddedThenOcr) &&
          !TimestampSources.UsesOcr(TimestampSource.Modified) && !TimestampSources.UsesMetadata(TimestampSource.Created), "mode dependency routing");
    var tried = new List<TimestampSource>();
    var fallback = await TimestampSources.ReadAsync(TimestampSource.EmbeddedThenOcr, (method, ct) =>
    {
        tried.Add(method);
        return Task.FromResult(method == TimestampSource.EmbeddedCreationTime
            ? OcrResult.Failed("no tag") with { Source = "Embedded" }
            : parsed with { Source = "OCR" });
    }, default);
    Check(tried.SequenceEqual(new[] { TimestampSource.EmbeddedCreationTime,TimestampSource.OverlayOcr }) &&
          fallback.Ok && fallback.Source == "OCR" && fallback.Note.Contains("Fallback"), "metadata-to-OCR fallback");
    tried.Clear();
    var firstOnly = await TimestampSources.ReadAsync(TimestampSource.OcrThenEmbedded, (method, ct) =>
    {
        tried.Add(method);
        return Task.FromResult(parsed with { Source = "OCR" });
    }, default);
    Check(firstOnly.Ok && tried.SequenceEqual(new[] { TimestampSource.OverlayOcr }), "fallback skips second source on success");
    using var fallbackCancel = new CancellationTokenSource();
    tried.Clear();
    bool fallbackCancelled = false;
    try
    {
        await TimestampSources.ReadAsync(TimestampSource.OcrThenEmbedded, (method, ct) =>
        {
            tried.Add(method); fallbackCancel.Cancel(); return Task.FromResult(OcrResult.Failed("test failure"));
        }, fallbackCancel.Token);
    }
    catch (OperationCanceledException) { fallbackCancelled = true; }
    Check(fallbackCancelled && tried.Count == 1, "fallback cancellation prevents second source");
    string fileDate = Path.Combine(videos,"a.MP4");
    File.SetLastWriteTimeUtc(fileDate, new DateTime(2026,12,25,1,2,3,DateTimeKind.Utc));
    var fsDate = TimestampSources.ReadFilesystem(fileDate, TimestampSource.Modified, default, TimeZoneInfo.Utc);
    Check(fsDate.Timestamp == "2026/12/25 01:02:03" && fsDate.Raw.EndsWith("UTC") && fsDate.Source == "File modification time", "filesystem modification provenance");
    var fsChecks = await new OcrEngine(new OrganizerPreferences { TimestampSource = TimestampSource.Created }).TestDependenciesAsync(default);
    Check(fsChecks.Contains("no external tools"), "filesystem mode requires no tool paths");
    var duplicateRows = BatchScanner.Order(new[] {
        new ScanRow("one.mp4", parsed), new ScanRow("two.mp4", parsed), new ScanRow("three.mp4", OcrResult.Failed("no date")),
        new ScanRow("four.mp4", TimestampParser.Parse("2026/12/25 01:02:03")) });
    Check(duplicateRows.Count(r=>r.DuplicateProposedName) == 2 && duplicateRows.Where(r=>r.DuplicateProposedName).All(r=>r.Status=="OK" && r.Note.Contains("conflict")), "all duplicate members flagged without changing extraction status");
    ScanCsv.Write(csv, duplicateRows);
    Check(File.ReadAllText(csv).Contains(",True") && File.ReadAllText(csv).Contains("DuplicateProposedName"), "duplicate flags exported");
    Check(TimestampSources.ComparisonReport("clip.mp4", parsed, alt, fsDate, fsDate).Contains("WARNING") &&
          TimestampSources.ComparisonReport("clip.mp4", parsed, alt, fsDate, fsDate).Contains("Raw:"), "full comparison report");
    string opSource = Path.Combine(temp, "Camera"), opDest = Path.Combine(temp, "Destination");
    Directory.CreateDirectory(opSource); Directory.CreateDirectory(opDest);
    string avi = Path.Combine(opSource, "DSCF0001.AVI");
    File.WriteAllText(avi, "sample AVI payload");
    var opOptions = new OrganizerPreferences { Source = opSource, Destination = opDest, FileAction = FileAction.Copy };
    var aviScan = await BatchScanner.ScanAsync(opOptions, null, default, (path, ct) => Task.FromResult(parsed));
    var aviRow = aviScan.Rows.Single();
    Check(aviRow.ProposedName.EndsWith(".avi") && aviRow.Snapshot is not null, "AVI scanned and extension retained");
    var mutatedScan = await BatchScanner.ScanAsync(opOptions, null, default, (path, ct) =>
    {
        File.AppendAllText(path, "changed during scan");
        return Task.FromResult(parsed);
    });
    Check(!mutatedScan.Rows.Single().Ocr.Ok && mutatedScan.Rows.Single().Error.Contains("changed during scan"),
          "enumerated snapshot detects modification during recognition");
    File.WriteAllText(avi, "sample AVI payload");
    aviScan = await BatchScanner.ScanAsync(opOptions, null, default, (path, ct) => Task.FromResult(parsed));
    aviRow = aviScan.Rows.Single();
    Check(!AviRecovery.IsSupported(avi), "ordinary or unrecognized AVI not recovered");
    Check(AviRecovery.Describe(avi).Contains("RIFF"), "unsupported AVI gives meaningful header diagnostic");
    var repairOptions = opOptions;
    var legacyPrefs = System.Text.Json.JsonSerializer.Deserialize<OrganizerPreferences>(
        """{"RecoverMalformedAvi":false,"ActiveProfile":"Legacy AVI","Profiles":[{"Name":"Legacy AVI","Crop":{"X":980,"Y":1000,"Width":720,"Height":75,"Threshold":180},"TimestampSource":0,"OcrFormat":"yyyy/MM/dd HH:mm:ss","MetadataZone":0,"OffsetMinutes":0,"RecoverMalformedAvi":false}]}""");
    Check(legacyPrefs?.ActiveProfile == "Legacy AVI" && legacyPrefs.Profiles.Single().IsValid &&
          legacyPrefs.Profiles.Single() == CameraProfile.Capture("Legacy AVI", legacyPrefs), "old AVI preference ignored, camera profile retained");
    bool scratchRequested = false;
    var bypass = await AviRecovery.RecoverIfSupportedAsync(Path.Combine(temp, "not-even-present.mp4"),
        () => { scratchRequested = true; return temp; }, new(), default);
    Check(bypass is null && !scratchRequested, "MP4 bypasses AVI file reads, dependency checks and scratch");
    var nonmatching = await AviRecovery.RecoverIfSupportedAsync(avi,
        () => { scratchRequested = true; return temp; }, new(), default);
    Check(nonmatching is null && !scratchRequested, "unrecognized AVI does not request recovery dependencies or scratch");
    var repairScan = await BatchScanner.ScanAsync(repairOptions, null, default,
        (path, ct) => Task.FromResult(parsed with { RecoveredAvi = true }));
    Check(repairScan.Rows.Single().ProposedName.EndsWith(".mp4"), "recovered AVI proposes MP4");
    Check(FileOperations.Plan(repairOptions, repairScan.Rows).Items.Single().Skip == "", "recovered AVI copy allowed");
    Check(FileOperations.Plan(repairOptions with { FileAction = FileAction.Move }, repairScan.Rows).Items.Single().Skip.Contains("requires Copy") &&
          FileOperations.Plan(repairOptions with { FileAction = FileAction.Rename }, repairScan.Rows).Items.Single().Skip.Contains("requires Copy"), "recovery cannot rename or move original");
    var opPlan = FileOperations.Plan(opOptions, aviScan.Rows);
    string opLog = Path.Combine(temp, "copy-log.csv");
    var copiedOp = await FileOperations.ExecuteAsync(opPlan, opLog, null, default);
    string aviTarget = opPlan.Items.Single().Target;
    Check(copiedOp.Rows.Single().Operation == "Copied" && File.Exists(avi) && File.ReadAllText(aviTarget) == "sample AVI payload" &&
          File.ReadAllText(opLog).Contains("START") && File.ReadAllText(opLog).Contains("Copied"), "copy staged, source retained, log");
    Check(FileOperations.Plan(opOptions, aviScan.Rows).Items.Single().Skip.Contains("exists"), "existing destination protected");
    var moveOptions = opOptions with { FileAction = FileAction.Move, SourceNamedSubfolder = false };
    var movedOp = await FileOperations.ExecuteAsync(FileOperations.Plan(moveOptions, aviScan.Rows), Path.Combine(temp,"move-log.csv"), null, default);
    Check(movedOp.Rows.Single().Operation == "Moved" && !File.Exists(avi) &&
          File.ReadAllText(Path.Combine(opDest, aviRow.ProposedName)) == "sample AVI payload", "move verifies content then removes source");
    string renameSource = Path.Combine(opSource, "rename.mp4");
    File.WriteAllText(renameSource, "rename payload");
    var renameRow = new ScanRow(renameSource, parsed, Snapshot: FileSnapshot.Read(renameSource));
    var renameOptions = opOptions with { FileAction = FileAction.Rename };
    var renameResult = await FileOperations.ExecuteAsync(FileOperations.Plan(renameOptions, new[]{renameRow}), Path.Combine(temp,"rename-log.csv"), null, default);
    Check(renameResult.Rows.Single().Operation == "Renamed" && !File.Exists(renameSource) &&
          File.Exists(Path.Combine(opSource, parsed.ProposedName)), "rename in place");
    string duplicate1 = Path.Combine(opSource, "dup1.mp4"), duplicate2 = Path.Combine(opSource, "dup2.mp4");
    File.WriteAllText(duplicate1,"one"); File.WriteAllText(duplicate2,"two");
    var conflictRows = new[]{new ScanRow(duplicate1, parsed, Snapshot: FileSnapshot.Read(duplicate1)),
        new ScanRow(duplicate2, parsed, Snapshot: FileSnapshot.Read(duplicate2))};
    Check(FileOperations.Plan(opOptions, conflictRows).Items.All(x=>x.Skip.Contains("duplicate")), "duplicate targets all skipped");
    var changedPlan = FileOperations.Plan(opOptions, new[]{conflictRows[0]});
    File.AppendAllText(duplicate1,"changed");
    var changedResult = await FileOperations.ExecuteAsync(changedPlan, Path.Combine(temp,"changed-log.csv"), null, default);
    Check(changedResult.Rows.Single().Operation.Contains("source changed") && File.Exists(duplicate1), "stale source rejected");
    bool insideRejected = false;
    try { FileOperations.Plan(opOptions with { Destination = opSource }, conflictRows); }
    catch (IOException) { insideRejected = true; }
    Check(insideRejected, "destination inside source rejected");
    using var opCancel = new CancellationTokenSource();
    opCancel.Cancel();
    var cancelledOp = await FileOperations.ExecuteAsync(FileOperations.Plan(opOptions, conflictRows), Path.Combine(temp,"cancel-log.csv"), null, opCancel.Token);
    Check(cancelledOp.Cancelled && File.Exists(duplicate1) && File.Exists(duplicate2), "cancelled operation retains originals");
    store.Save(new AppSettings { Organizer = moveOptions });
    Check(store.Load().Settings.Organizer is { FileAction: FileAction.Move, SourceNamedSubfolder: false } storedOp &&
          storedOp.Destination == opDest, "operation preferences round trip");
    // Optional real camera fixtures, not bundled in the public source archive.
    if (args.Length == 4 && args[0] == "--avi-fixtures")
    {
        string fixtureFolder = Path.GetFullPath(args[1]);
        var fixtureOptions = new OrganizerPreferences {
            FFmpeg = Path.GetFullPath(args[2]), FFprobe = Path.GetFullPath(args[3])
        };
        foreach (var source in Directory.GetFiles(fixtureFolder).Where(p => Path.GetExtension(p).Equals(".avi", StringComparison.OrdinalIgnoreCase)))
        {
            string name = Path.GetFileNameWithoutExtension(source);
            string work = Path.Combine(temp, "fixture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            var snapshot = FileSnapshot.Read(source);
            var autoResult = await new OcrEngine(fixtureOptions with { TimestampSource = TimestampSource.Modified }).ReadTimestampAsync(source, default);
            Check(autoResult.Ok && autoResult.RecoveredAvi && autoResult.ProposedName.EndsWith(".mp4"), name + ": automatic scan recovery, no setting required");
            Check(AviRecovery.IsSupported(source) && AviRecovery.Describe(source) == "Supported camera signature.", name + ": recognized camera header");
            var rawFrame = await new OcrEngine(fixtureOptions).LoadFrameAsync(source, default);
            Check(rawFrame.RecoveredAvi && rawFrame.Image.Length > 8 &&
                rawFrame.Image.Take(8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}), name + ": recovered calibration PNG");
            bool missingProbeReported = false, allocated = false;
            try
            {
                await AviRecovery.RecoverIfSupportedAsync(source,
                    () => { allocated = true; return work; },
                    fixtureOptions with { FFprobe = Path.Combine(work, "missing-ffprobe.exe") }, default);
            }
            catch (FileNotFoundException ex) { missingProbeReported = ex.Message.Contains("FFprobe"); }
            Check(missingProbeReported && !allocated, name + ": matching AVI alone requires FFprobe before scratch allocation");
            string variant = Path.Combine(work, "header-length-mismatch.avi");
            File.Copy(source, variant);
            using (var variantStream = new FileStream(variant, FileMode.Append, FileAccess.Write)) variantStream.WriteByte(0);
            Check(!AviRecovery.IsSupported(variant) && AviRecovery.Describe(variant).Contains("RIFF declared length"), name + ": unsupported length is diagnosed without relaxing guards");
            string? repaired = await AviRecovery.RecoverIfSupportedAsync(source, work, fixtureOptions, default);
            Check(repaired is not null && File.Exists(repaired), name + ": repaired output validated");
            Check(FileSnapshot.Read(source) == snapshot, name + ": original unchanged");
            // Decode every frame and sample, not just container metadata.
            await ProcessRunner.CheckedAsync(fixtureOptions.FFmpeg,
                ["-v", "error", "-xerror", "-i", repaired!, "-map", "0:v:0", "-map", "0:a:0", "-f", "null", "-"], default);
            Check(true, name + ": full video/audio decode passed");
            string reference = Path.Combine(fixtureFolder, name + ".repaired.mp4");
            if (File.Exists(reference))
            {
                async Task<string> MediaHash(string path) =>
                    (await ProcessRunner.CheckedAsync(fixtureOptions.FFmpeg, ["-v", "error", "-i", path, "-map", "0:v", "-map", "0:a", "-f", "streamhash", "-hash", "sha256", "-"], default)).Stdout.Trim();
                Check(await MediaHash(repaired!) == await MediaHash(reference), name + ": decoded video and audio match reference");
            }
        }
    }
    Console.WriteLine($"{checks} checks passed.");
    return 0;
}
catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
finally { Directory.Delete(temp, true); }

sealed class InlineProgress<T>(Action<T> callback):IProgress<T>
{ public void Report(T value)=>callback(value); }
