using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TrailCam.Shared.Editor;

namespace TrailCamEditor;

public partial class MainWindow
{
    private string EditorDataRoot=>Path.GetDirectoryName(store.PathName)!;
    private string ExportLogsRoot=>Path.Combine(EditorDataRoot,"ExportLogs");
    private string EditingHistoryRoot=>Path.Combine(EditorDataRoot,"History");

    private (ExportSettings Settings,string Folder)? ShowExportOptions(ExportPlan plan)
    {
        var w=SessionDialog("Export individual clips",650);
        var root=new StackPanel{Margin=new Thickness(18)};
        root.Children.Add(new TextBlock{Text="Export individual clips",FontSize=23,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)});
        int copies=plan.Jobs.Count(j=>j.Copy);
        root.Children.Add(new TextBlock{Text=$"{plan.Jobs.Length:N0} output videos · {copies:N0} unchanged copies · {plan.Jobs.Length-copies:N0} H.264 encodes · {plan.Excluded:N0} excluded",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        TextBox Box(string value)
        {
            var t=new TextBox{Text=value,Padding=new Thickness(6)};
            t.SetResourceReference(Control.BackgroundProperty,"WindowBrush");t.SetResourceReference(Control.ForegroundProperty,"TextBrush");
            t.SetResourceReference(Control.BorderBrushProperty,"BorderBrush");t.SetResourceReference(TextBox.CaretBrushProperty,"TextBrush");return t;
        }
        var folder=Box(prefs.OutputFolder);
        root.Children.Add(new TextBlock{Text="Output folder",Margin=new Thickness(0,0,0,4)});
        var dock=new DockPanel{Margin=new Thickness(0,0,0,10)};
        var browse=new Button{Content="Browse...",Margin=new Thickness(8,0,0,0)};DockPanel.SetDock(browse,Dock.Right);
        dock.Children.Add(browse);dock.Children.Add(folder);root.Children.Add(dock);
        browse.Click+=(_,_)=>{
            var picker=new OpenFolderDialog{Title="Choose individual output folder"};
            if(Directory.Exists(folder.Text))picker.InitialDirectory=folder.Text;
            if(picker.ShowDialog(w)==true)folder.Text=picker.FolderName;
        };
        ComboBox Choice(string label,string[] rows,int selected)
        {
            root.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,4,0,4)});
            var box=new ComboBox{ItemsSource=rows,SelectedIndex=selected,Margin=new Thickness(0,0,0,6),MinHeight=30};root.Children.Add(box);return box;
        }
        var encoder=Choice("Encoder",["NVENC + CPU fallback","CPU only"],Math.Clamp(renderOptions.Encoder,0,1));
        var workers=Choice("Parallel workers",["1 worker","2 workers","4 workers"],Math.Clamp(renderOptions.Workers,0,2));
        var quality=Choice("Video bitrate",["Match source bitrate","Compact — 4 Mbps","Standard — 6 Mbps","High — 8 Mbps","Very high — 10 Mbps","Maximum — 12 Mbps","Custom bitrate"],Math.Clamp(renderOptions.Quality,0,6));
        root.Children.Add(new TextBlock{Text="Custom Mbps",Margin=new Thickness(0,4,0,4)});
        var custom=Box(renderOptions.CustomMbps);root.Children.Add(custom);custom.IsEnabled=quality.SelectedIndex==6;
        quality.SelectionChanged+=(_,_)=>custom.IsEnabled=quality.SelectedIndex==6;
        var notes=new TextBlock{Text="Full recordings retain their original bytes. Trimmed and split clips retain source dimensions and frame timing; audio is encoded as AAC 64 kbps if present. Existing files are never overwritten.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,8)};
        notes.SetResourceReference(StyleProperty,"MutedText");root.Children.Add(notes);
        var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};root.Children.Add(error);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var start=new Button{Content="Export",MinWidth=100,IsDefault=true,Margin=new Thickness(0,0,8,0)};
        buttons.Children.Add(start);buttons.Children.Add(new Button{Content="Cancel",MinWidth=80,IsCancel=true});root.Children.Add(buttons);
        (ExportSettings Settings,string Folder)? result=null;
        start.Click+=(_,_)=>{
            try
            {
                string target=folder.Text.Trim();
                plan.ValidateDestination(target);
                if(!decimal.TryParse(custom.Text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var rate)||rate<.1m||rate>100m||decimal.Round(rate,3)!=rate)
                    throw new IOException("Enter a custom bitrate from 0.1 to 100 Mbps (up to three decimal places).");
                int count=1<<workers.SelectedIndex;
                result=(new ExportSettings(encoder.SelectedIndex==0,count,quality.SelectedIndex,rate.ToString("0.###",CultureInfo.InvariantCulture)),Path.GetFullPath(target));
                w.DialogResult=true;
            }
            catch(Exception ex){error.Text=ex.Message;}
        };
        w.MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-40);
        w.Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        w.ShowDialog();return result;
    }
    private async void ExportClipsClick(object sender,RoutedEventArgs e)
    {
        if(queueBusy||dragging||opening||FrameBusy||scrub!=ScrubPhase.Idle||batch.Pending!=0||batch.Approved==0)return;
        if(!File.Exists(prefs.FFmpeg)||!File.Exists(prefs.FFprobe)){SessionError("Configure FFmpeg and FFprobe first.");return;}
        queueBusy=true;RefreshControls();
        try
        {
            if(player?.State==VlcState.Playing)player.Pause(true);
            var snapshot=CaptureSession();var plan=ExportPlan.Build(snapshot);
            var choice=ShowExportOptions(plan);if(choice is null){Status.Text="Export setup canceled.";return;}
            var (options,folder)=choice.Value;
            using var cts=new CancellationTokenSource();compiling=cts;compilePhase=compileCount=0;
            BatchSummaryPanel.Visibility=Visibility.Collapsed;CompileProgressPanel.Visibility=Visibility.Visible;CompileProgressBar.Value=0;CompileProgressText.Text="Preparing export…";CancelCompileButton.Content="Cancel export";StartOperationTiming();
            RefreshControls();
            var progress=new Progress<CompileProgress>(p=>{
                if(compiling!=cts||cts.IsCancellationRequested||p.Phase<compilePhase)return;
                compilePhase=p.Phase;compileCount=Math.Max(compileCount,p.Done);SetOperationProgress(p);
                CompileProgressBar.Value=p.Phase==4?99:90d*(p.Fraction>=0?p.Fraction:compileCount/(double)Math.Max(1,p.Total));
                CompileProgressText.Text=p.Detail;Status.Text=p.Detail;UpdateCompileControls();
            });
            string ffmpeg=prefs.FFmpeg,ffprobe=prefs.FFprobe,logs=ExportLogsRoot;string? session=sessionPath;
            var result=await Task.Run(()=>IndividualExporter.RunAsync(plan,options,ffmpeg,ffprobe,folder,logs,session,progress,cts.Token));
            StopOperationTiming();compiling=null;UpdateCompileControls();
            if(result.Success)await RefreshSourceHistoryAsync();
            // Preserve legacy session semantics: only individual export finalizes.
            prefs=prefs with {OutputFolder=folder};
            renderOptions=renderOptions with {Completed=result.Success,LastReport=result.Report[..Math.Min(result.Report.Length,65000)],
                RenderMs=result.ElapsedMs,OutputBytes=result.Bytes,OutputKnown=result.Success,Encoder=options.Nvenc?0:1,
                Workers=options.Workers==4?2:options.Workers==2?1:0,Quality=options.Quality,CustomMbps=options.CustomMbps};
            MarkSessionDirty();SaveSettings();RefreshLabels();RefreshReviewSummary();
            CompileProgressBar.Value=result.Success?100:0;
            Status.Text=result.Success?"Individual export complete":result.Canceled?"Individual export canceled":"Individual export failed";
            CompileProgressText.Text=Status.Text;
            ShowCompileReport(result.Report,result.Success?result.Folder:null,result.Logs,"Finalization report");
        }
        catch(Exception ex){SessionError("Individual export could not start: "+ex.Message);}
        finally{StopOperationTiming();compiling=null;queueBusy=false;CancelCompileButton.Content="Cancel compilation";CompileProgressPanel.Visibility=Visibility.Collapsed;BatchSummaryPanel.Visibility=Visibility.Visible;RefreshControls();}
    }
    private void LastFinalizationClick(object sender,RoutedEventArgs e)
    {
        if(queueBusy)return;
        if(string.IsNullOrWhiteSpace(renderOptions.LastReport)){Status.Text="No finalization report for the current session.";return;}
        ShowCompileReport(renderOptions.LastReport,title:"Last finalization report (historical)");
    }
    private void EditingHistoryClick(object sender,RoutedEventArgs e)
    {
        try{Directory.CreateDirectory(EditingHistoryRoot);OpenPath(EditingHistoryRoot);}
        catch(Exception ex){SessionError("Could not open editing history: "+ex.Message);}
    }
    private string FinalizationStats(long[] knownSizes)
    {
        if(renderOptions.RenderMs<=0&&!renderOptions.OutputKnown)return "";
        string info="\nLast finalization attempt: "+Format(renderOptions.RenderMs);
        if(renderOptions.OutputKnown)
        {
            info+=$"\nLast successful attempt output size: {renderOptions.OutputBytes/(1024d*1024*1024):0.00} GiB";
            if(knownSizes.Length==batch.Total&&knownSizes.Sum()>0)info+=$"\nStorage reduction for that run: {100d*(1-renderOptions.OutputBytes/(double)knownSizes.Sum()):0.0}%";
        }
        return info+"\nFinalization figures are historical.";
    }
}
