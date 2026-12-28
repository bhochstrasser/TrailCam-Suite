using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TrailCam.Shared.Editor;
using TrailCam.UI;

namespace TrailCamEditor;

public partial class MainWindow
{
    private CancellationTokenSource? compiling;
    private int compilePhase, compileCount;
    private readonly Stopwatch operationClock=new(),stageClock=new();
    private System.Windows.Threading.DispatcherTimer? operationTimer;
    private CompileProgress? latestProgress;
    private double lastFraction;
    private TimeSpan lastUpdate;
    private void StartOperationTiming()
    {
        latestProgress=null;lastFraction=-1;operationClock.Restart();stageClock.Restart();
        CompileTimingText.Text="Elapsed: 00:00:00";
        operationTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        operationTimer.Tick+=(_,_)=>RefreshOperationTiming();operationTimer.Start();
    }
    private void StopOperationTiming()
    {
        operationTimer?.Stop();operationTimer=null;operationClock.Stop();stageClock.Stop();
    }
    private void SetOperationProgress(CompileProgress p)
    {
        if(latestProgress is null||p.Phase!=latestProgress.Phase||
            (p.Phase==3&&p.Detail!=latestProgress.Detail))stageClock.Restart();
        latestProgress=p;lastFraction=p.Fraction;lastUpdate=stageClock.Elapsed;
        RefreshOperationTiming();
    }
    private void RefreshOperationTiming()
    {
        string text="Elapsed: "+operationClock.Elapsed.ToString(@"hh\:mm\:ss");
        if(latestProgress is { } p)
        {
            text+=" · Stage: "+stageClock.Elapsed.ToString(@"hh\:mm\:ss");
            if(lastFraction>=0)text+=$" · {lastFraction:P0} of stage";
            if(p.Speed>0&&lastFraction>0&&lastFraction<1)
            {
                double remaining=lastUpdate.TotalSeconds*(1-lastFraction)/lastFraction;
                if(double.IsFinite(remaining)&&remaining<86400)text+=" · Stage remaining: ~"+TimeSpan.FromSeconds(Math.Max(0,remaining)).ToString(@"hh\:mm\:ss");
                text+=$" · Speed: {p.Speed:0.0}×";
            }
        }
        CompileTimingText.Text=text;CompileTimingText.ToolTip=text;
    }
    private CompileResult? lastCompilation;
    private string CompileLogsRoot => Path.Combine(Path.GetDirectoryName(store.PathName)!, "CompileLogs");

    private void UpdateCompileControls()
    {
        bool ready=initialized&&!queueBusy&&!dragging&&!opening&&!FrameBusy&&scrub==ScrubPhase.Idle;
        CompileButton.IsEnabled=ExportClipsButton.IsEnabled=ready&&batch.Pending==0&&batch.Approved>0;
        CompileButton.ToolTip=batch.Approved==0?"Accept at least one recording before compiling":
            batch.Pending>0?"Review every recording before compiling":"Compile retained segments directly into one MP4";
        CancelCompileButton.IsEnabled=compiling is { IsCancellationRequested:false }&&compilePhase<4;
        LastCompileMenu.IsEnabled=CompileLogsMenu.IsEnabled=CompileHistoryMenu.IsEnabled=EditingHistoryMenu.IsEnabled=initialized&&!queueBusy;
        LastFinalizationMenu.IsEnabled=initialized&&!queueBusy&&!string.IsNullOrWhiteSpace(renderOptions.LastReport);
    }

    private string DefaultCompilePath(CompilePlan plan,CompileSettings options)
    {
        string directory=options.Directory;
        if(!Directory.Exists(directory)) directory=prefs.OutputFolder;
        if(!Directory.Exists(directory)) directory=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if(!Directory.Exists(directory)) directory=Path.GetDirectoryName(plan.Session.Recordings[0].Path)!;
        string name=Path.GetFileNameWithoutExtension(sessionPath)??"TrailCamCompilation";
        if(string.IsNullOrWhiteSpace(name))name="TrailCamCompilation";
        if(plan.Segments.All(s=>s.Date.HasValue))
        {
            var first=plan.Segments.Min(s=>s.Date)!.Value;var last=plan.Segments.Max(s=>s.Date)!.Value;
            name=first==last?"TrailCam"+first.ToString("MMMMyyyy_dd",CultureInfo.InvariantCulture):
                "TrailCam"+first.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+"_to_"+last.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        }
        return Path.Combine(directory,name+".mp4");
    }

    private (CompileSettings Options,string Output)? ShowCompileOptions(CompilePlan plan,CompileSettings saved)
    {
        var w=SessionDialog("Compile video",720);
        w.MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-40);
        var root=new StackPanel { Margin=new Thickness(18) };
        w.Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        root.Children.Add(new TextBlock{Text="Compile video",FontSize=23,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
        root.Children.Add(new TextBlock{Text=$"{plan.Session.Recordings.Length-plan.Excluded:N0} approved recordings · {plan.Segments.Length:N0} retained segments · {plan.Excluded:N0} excluded\n1080p · 29.97 fps · {Format((CompilePlan.FrameUs(plan.TotalFrames)+500)/1000)}",Margin=new Thickness(0,0,0,12)});
        TextBox Box(string value)
        {
            var b=new TextBox{Text=value,Padding=new Thickness(6),VerticalContentAlignment=VerticalAlignment.Center};
            b.SetResourceReference(Control.BackgroundProperty,"WindowBrush");b.SetResourceReference(Control.ForegroundProperty,"TextBrush");
            b.SetResourceReference(Control.BorderBrushProperty,"BorderBrush");b.SetResourceReference(TextBox.CaretBrushProperty,"TextBrush");
            return b;
        }
        root.Children.Add(new TextBlock{Text="Output MP4 (new file)",Margin=new Thickness(0,0,0,4)});
        var output=Box(DefaultCompilePath(plan,saved));
        var outputDock=new DockPanel{Margin=new Thickness(0,0,0,8)};
        var browse=new Button{Content="Browse...",Margin=new Thickness(8,0,0,0)};
        DockPanel.SetDock(browse,Dock.Right);outputDock.Children.Add(browse);outputDock.Children.Add(output);root.Children.Add(outputDock);
        browse.Click+=(_,_)=>{
            var picker=new SaveFileDialog{Title="Choose a new compiled video",Filter="MP4 video (*.mp4)|*.mp4",DefaultExt=".mp4",AddExtension=true,OverwritePrompt=false};
            try
            {
                picker.FileName=Path.GetFileName(output.Text);
                string? dir=Path.GetDirectoryName(output.Text);if(Directory.Exists(dir)) picker.InitialDirectory=dir;
            }catch(ArgumentException){}
            if(picker.ShowDialog(w)==true) output.Text=picker.FileName;
        };
        var grid=new Grid{Margin=new Thickness(0,0,0,8)};
        grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        root.Children.Add(grid);
        void Field(int row,int col,string label,FrameworkElement control)
        {
            while(grid.RowDefinitions.Count<=row)grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var stack=new StackPanel{Margin=col==0?new Thickness(0,4,8,4):new Thickness(8,4,0,4)};
            stack.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,0,0,4)});
            stack.Children.Add(control);Grid.SetRow(stack,row);Grid.SetColumn(stack,col);grid.Children.Add(stack);
        }
        ComboBox Choice(string[] choices,int index)=>new(){ItemsSource=choices,SelectedIndex=index,MinHeight=30};
        var codec=Choice(new[]{"H.264 / AVC","H.265 / HEVC","AV1"},(int)saved.Codec);
        var encoder=Choice(new[]{"NVIDIA NVENC (GPU)","CPU software encoding"},saved.Nvenc?0:1);
        var rate=Box(saved.Mbps.ToString("0.###",CultureInfo.InvariantCulture));
        var workers=Choice(Enumerable.Range(1,8).Select(i=>$"{i} worker"+(i==1?"":"s")).ToArray(),saved.Workers-1);
        var preset=Choice(new[]{"P5 — Balanced","P7 — Quality"},saved.Preset==7?1:0);
        var channels=Choice(new[]{"Mono (1 channel)","Stereo (2 channels)"},saved.Channels-1);
        int[] fadeTimes={500,1000,1500,2000,3000,5000};
        var fade=Choice(fadeTimes.Select(ms=>$"{ms/1000d:0.0} s").ToArray(),Array.IndexOf(fadeTimes,saved.FadeMs));
        var decode=Choice(new[]{"CPU decode","CUDA decode (CPU fallback)"},saved.CudaDecode?1:0);
        Field(0,0,"Video codec",codec);Field(0,1,"Encoder",encoder);
        Field(1,0,"Target bitrate (Mbps)",rate);Field(1,1,"Parallel workers",workers);
        Field(2,0,"NVENC preset",preset);Field(2,1,"Audio channels · AAC 192 kbps",channels);
        Field(3,0,"Fade duration",fade);Field(3,1,"Decode mode",decode);
        CheckBox Check(string label,bool state,bool enabled=true)
        {
            var c=new CheckBox{Content=label,IsChecked=state,IsEnabled=enabled,Margin=new Thickness(0,3,18,3)};
            c.SetResourceReference(Control.ForegroundProperty,"TextBrush");return c;
        }
        var opening=Check("Opening fade",saved.OpeningFade);
        var closing=Check("Closing fade",saved.ClosingFade);
        var dates=Check("Fade between dates",saved.DateFades&&plan.DateEligible,plan.DateEligible);
        var audio=Check("Fade audio with video",saved.AudioFades);
        var verify=Check("Full decode verification",saved.VerifyDecode);
        var verifyCuda=Check("Use NVIDIA CUDA for verification (CPU fallback)",saved.VerifyCuda,saved.VerifyDecode);
        verify.Checked+=(_,_)=>verifyCuda.IsEnabled=true;verify.Unchecked+=(_,_)=>verifyCuda.IsEnabled=false;
        var transitions=new WrapPanel{Margin=new Thickness(0,2,0,4)};
        foreach(var c in new[]{opening,closing,dates,audio})transitions.Children.Add(c);
        root.Children.Add(transitions);
        var note=new TextBlock{Text=plan.DateNote,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,5)};
        note.SetResourceReference(StyleProperty,"MutedText");root.Children.Add(note);root.Children.Add(verify);root.Children.Add(verifyCuda);
        var estimate=new TextBlock{Margin=new Thickness(0,8,0,4),TextWrapping=TextWrapping.Wrap};root.Children.Add(estimate);
        var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};root.Children.Add(error);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var start=new Button{Content="Compile",MinWidth=100,IsDefault=true,Margin=new Thickness(0,0,8,0)};
        var cancel=new Button{Content="Cancel",MinWidth=80,IsCancel=true};actions.Children.Add(start);actions.Children.Add(cancel);root.Children.Add(actions);
        var current=saved;var prior=saved.Codec;
        bool RateValid(CompileCodec c,out decimal value)=>decimal.TryParse(rate.Text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)&&value>=.1m&&value<=CompileSettings.MaxMbps(c)&&decimal.Round(value,3)==value;
        void Update()
        {
            bool nv=encoder.SelectedIndex==0;
            preset.IsEnabled=decode.IsEnabled=nv;
            bool valid=RateValid((CompileCodec)codec.SelectedIndex,out var mbps);
            if(valid)
            {
                double seconds=CompilePlan.FrameUs(plan.TotalFrames)/1e6;
                estimate.Text=$"Estimated output: {((double)mbps+.192)*seconds/8000:0.000} GB (actual varies) · temporary staging requires additional free space.";
                error.Text="";
            }
            else {estimate.Text="Enter a valid target bitrate.";error.Text=$"Allowed: 0.1–{CompileSettings.MaxMbps((CompileCodec)codec.SelectedIndex)} Mbps, up to 3 decimal places.";}
            start.IsEnabled=valid;
        }
        codec.SelectionChanged+=(_,_)=>{
            if(RateValid(prior,out var r)) current=current.WithRate(prior,r);
            prior=(CompileCodec)codec.SelectedIndex;current=current with {Codec=prior};
            rate.Text=current.Mbps.ToString("0.###",CultureInfo.InvariantCulture);Update();
        };
        encoder.SelectionChanged+=(_,_)=>Update();rate.TextChanged+=(_,_)=>Update();
        (CompileSettings Options,string Output)? result=null;
        start.Click+=(_,_)=>{
            try
            {
                if(!RateValid(prior,out var value))return;
                if(!Path.IsPathFullyQualified(output.Text.Trim())) throw new IOException("Enter a complete output pathname.");
                string path=Path.GetFullPath(output.Text.Trim());
                DirectCompiler.ValidateDestination(path);
                current=current.WithRate(prior,value) with
                {
                    Codec=prior,Nvenc=encoder.SelectedIndex==0,CudaDecode=decode.SelectedIndex==1,
                    Workers=workers.SelectedIndex+1,Preset=preset.SelectedIndex==1?7:5,Channels=channels.SelectedIndex+1,
                    FadeMs=fadeTimes[fade.SelectedIndex],OpeningFade=opening.IsChecked==true,ClosingFade=closing.IsChecked==true,
                    DateFades=plan.DateEligible?dates.IsChecked==true:saved.DateFades,AudioFades=audio.IsChecked==true,
                    VerifyDecode=verify.IsChecked==true,VerifyCuda=verifyCuda.IsChecked==true,Directory=Path.GetDirectoryName(path)!
                };
                result=(current,path);w.DialogResult=true;
            }
            catch(Exception ex){error.Text=ex.Message;}
        };
        Update();w.ShowDialog();return result;
    }
    private async void CompileClick(object sender,RoutedEventArgs e)
    {
        if(queueBusy||dragging||opening||FrameBusy||scrub!=ScrubPhase.Idle||batch.Pending!=0||batch.Approved==0)return;
        if(!File.Exists(prefs.FFmpeg)||!File.Exists(prefs.FFprobe))
        {SessionError("Configure FFmpeg and FFprobe in Settings before compiling.");return;}
        if(!Path.IsPathFullyQualified(prefs.FFmpeg)||!Path.IsPathFullyQualified(prefs.FFprobe))
        {SessionError("Configure absolute FFmpeg and FFprobe executable paths.");return;}
        // Do not alter the current reviewed edit plan or legacy finalization state.
        queueBusy=true;RefreshControls();
        try
        {
            if(player?.State==VlcState.Playing)player.Pause(true);
            var snapshot=CaptureSession();
            var settings=(prefs.Compilation??new CompileSettings()).Normalized();
            var keys=new Dictionary<string,DateTime>(calendarDates,ReviewQueue.Paths);
            Status.Text="Preparing compilation plan…";
            var plan=await Task.Run(()=>CompilePlan.Build(snapshot,settings,p=>keys.TryGetValue(p,out var date)?date:ReviewQueue.DateKey(p)));
            var choice=ShowCompileOptions(plan,settings);
            if(choice is null){Status.Text="Compilation setup canceled.";return;}
            var (options,output)=choice.Value;
            prefs=prefs with {Compilation=options};SaveSettings();
            using var cancellation=new CancellationTokenSource();compiling=cancellation;
            compilePhase=0;compileCount=0;
            BatchSummaryPanel.Visibility=Visibility.Collapsed;CompileProgressPanel.Visibility=Visibility.Visible;CompileProgressBar.Value=0;CompileProgressText.Text="Preparing compilation…";StartOperationTiming();
            RefreshControls();
            var progress=new Progress<CompileProgress>(p=>{
                if(compiling!=cancellation||cancellation.IsCancellationRequested||p.Phase<compilePhase)return;
                compilePhase=p.Phase;compileCount=Math.Max(compileCount,p.Done);SetOperationProgress(p);
                CompileProgressBar.Value=p.Phase switch
                {
                    0=>5d*p.Done/Math.Max(1,p.Total),
                    1=>5+80d*(p.Fraction>=0?p.Fraction:compileCount/(double)Math.Max(1,p.Total)),
                    2=>85+9*Math.Max(0,p.Fraction),3=>94+5*Math.Max(0,p.Fraction),_=>99
                };
                CompileProgressText.Text=p.Detail;
                Status.Text=p.Phase==0?$"{p.Detail} · {p.Done:N0}/{p.Total:N0} checked":p.Phase==1?$"{p.Detail} · {compileCount:N0}/{p.Total:N0} encoded":p.Detail;
                UpdateCompileControls();
            });
            string ffmpeg=prefs.FFmpeg,probe=prefs.FFprobe,logs=CompileLogsRoot;string? session=sessionPath;
            var result=await Task.Run(()=>DirectCompiler.RunAsync(plan,options,ffmpeg,probe,output,logs,session,progress,cancellation.Token));
            StopOperationTiming();lastCompilation=result;
            compiling=null;UpdateCompileControls();
            if(result.Success)await RefreshSourceHistoryAsync();
            CompileProgressBar.Value=result.Success?100:0;
            CompileProgressText.Text=result.Success?"Compilation complete":result.Canceled?"Compilation canceled":"Compilation failed";
            Status.Text=CompileProgressText.Text;
            compiling=null;
            ShowCompileReport(result.Report,result.Success?result.Output:null,result.Logs);
        }
        catch(Exception ex){SessionError("Compilation could not start: "+ex.Message);}
        finally{StopOperationTiming();compiling=null;queueBusy=false;CompileProgressPanel.Visibility=Visibility.Collapsed;BatchSummaryPanel.Visibility=Visibility.Visible;RefreshControls();}
    }
    private void CancelCompileClick(object sender,RoutedEventArgs e)
    {
        var running=compiling;
        if(running is null||running.IsCancellationRequested||compilePhase>=4)return;
        running.Cancel();CompileProgressText.Text="Canceling… waiting for active operations";Status.Text=CompileProgressText.Text;UpdateCompileControls();
    }
    private void OpenPath(string path)
    {
        try {Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch(Exception ex){SessionError("Could not open: "+ex.Message);}
    }
    private void ShowCompileReport(string report,string? output=null,string? logs=null,string title="Compilation report",Window? owner=null)
    {
        var w=SessionDialog(title,720);
        if(owner is not null)w.Owner=owner;
        w.SizeToContent=SizeToContent.Manual;w.Height=490;w.ResizeMode=ResizeMode.CanResize;w.MinHeight=300;w.MinWidth=480;
        var dock=new DockPanel{Margin=new Thickness(16)};w.Content=dock;
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(buttons,Dock.Bottom);dock.Children.Add(buttons);
        void Add(string title,Action click){var b=new Button{Content=title,Margin=new Thickness(6,0,0,0)};b.Click+=(_,_)=>click();buttons.Children.Add(b);}
        if(output is not null&&File.Exists(output)){Add("Play video",()=>OpenPath(output));Add("Open folder",()=>OpenPath(Path.GetDirectoryName(output)!));}
        if(output is not null&&Directory.Exists(output))Add("Open folder",()=>OpenPath(output));
        if(logs is not null&&Directory.Exists(logs))Add("View logs",()=>OpenPath(logs));
        Add("Close",()=>w.Close());
        var text=new TextBox{Text=report,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8)};
        text.SetResourceReference(Control.BackgroundProperty,"WindowBrush");text.SetResourceReference(Control.ForegroundProperty,"TextBrush");
        text.SetResourceReference(Control.BorderBrushProperty,"BorderBrush");dock.Children.Add(text);w.ShowDialog();
    }
    private void LastCompileClick(object sender,RoutedEventArgs e)
    {
        if(queueBusy)return;
        try
        {
            if(lastCompilation is { } last){ShowCompileReport(last.Report,last.Success?last.Output:null,last.Logs);return;}
            var file=Directory.Exists(CompileLogsRoot)?Directory.EnumerateDirectories(CompileLogsRoot).OrderByDescending(p=>p,StringComparer.Ordinal)
                .Select(p=>Path.Combine(p,"summary.txt")).FirstOrDefault(File.Exists):null;
            if(file is null){Status.Text="No compilation report yet.";return;}
            ShowCompileReport(File.ReadAllText(file),logs:Path.GetDirectoryName(file));
        }
        catch(Exception ex){SessionError("Could not read compilation report: "+ex.Message);}
    }
    private void CompileLogsClick(object sender,RoutedEventArgs e)
    {
        try{Directory.CreateDirectory(CompileLogsRoot);OpenPath(CompileLogsRoot);}
        catch(Exception ex){SessionError("Could not open compilation logs: "+ex.Message);}
    }
}
