using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TrailCam.Shared.Editor;
using TrailCam.Shared;

namespace TrailCamEditor;

internal sealed class EditorSettingsWindow : Window
{
    private readonly TextBox vlc, ffmpeg, ffprobe;
    private readonly Dictionary<TextBox,TextBlock> versions=new();
    private CancellationTokenSource? diagnostics;
    public EditorPreferences Result { get; private set; }
    public EditorSettingsWindow(Window owner, EditorPreferences prefs)
    {
        // WPF's implicit Window style does not automatically style this derived
        // window. Resolve the shared style explicitly and use live theme brushes.
        SetResourceReference(StyleProperty, typeof(Window));
        SetResourceReference(BackgroundProperty, "WindowBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        Result = prefs;
        Owner = owner; Title = "TrailCam Editor — Settings";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 690; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        var root = new StackPanel { Margin = new Thickness(18) };
        Content = root;
        root.Children.Add(new TextBlock { Text = "Dependencies", FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,12) });
        vlc = Add("64-bit VLC 3.x folder", prefs.VlcFolder, true);
        ffmpeg = Add("FFmpeg executable (frame preview and compilation)", prefs.FFmpeg, false);
        ffprobe = Add("FFprobe executable (frame preview and compilation)", prefs.FFprobe, false);
        var feedback = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };
        var check = new Button { Content = "Test dependencies", HorizontalAlignment = HorizontalAlignment.Left };
        var bundled = DependencyLocator.Bundled(AppKind.Editor,AppContext.BaseDirectory);
        var reset = new Button { Content = "Use bundled tools", Margin = new Thickness(8,0,0,0), IsEnabled=bundled.All(d=>d.Located) };
        reset.ToolTip = reset.IsEnabled ? "Use the shared Tools folder; click Save to apply." : "Bundled FFmpeg, FFprobe and VLC are not all present.";
        var checks = new WrapPanel();checks.Children.Add(check);checks.Children.Add(reset);root.Children.Add(checks);root.Children.Add(feedback);
        reset.Click+=(_,_)=>{ffmpeg.Text=bundled[0].Location!;ffprobe.Text=bundled[1].Location!;vlc.Text=bundled[2].Location!;feedback.Text="Bundled tools selected. Save to apply.";};
        var delay=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(450) };
        async Task Refresh(bool explicitTest)
        {
            delay.Stop(); diagnostics?.Cancel();
            using var cts=new CancellationTokenSource(); diagnostics=cts;
            foreach(var box in versions.Keys)versions[box].Text="Checking...";
            try
            {
                var v=DependencyDiagnostics.Vlc(vlc.Text.Trim());
                var f=DependencyDiagnostics.Executable(ffmpeg.Text.Trim(),false,cts.Token);
                var p=DependencyDiagnostics.Executable(ffprobe.Text.Trim(),false,cts.Token);
                await Task.WhenAll(f,p);
                if(cts.IsCancellationRequested)return;
                Show(vlc,v);Show(ffmpeg,f.Result);Show(ffprobe,p.Result);
                if(explicitTest)feedback.Text=v.Ready&&f.Result.Ready&&p.Result.Ready?"Dependencies located and tested. VLC playback is checked when applied.":"One or more dependencies need attention.";
            }
            catch(OperationCanceledException){}
            finally{if(ReferenceEquals(diagnostics,cts))diagnostics=null;}
        }
        void Show(TextBox box,ToolDiagnostic result)
        {
            versions[box].Text=result.Detail;versions[box].ToolTip=result.Path+"\n"+result.Detail;
        }
        delay.Tick+=async (_,_)=>await Refresh(false);
        foreach(var box in versions.Keys)box.TextChanged+=(_,_)=>{diagnostics?.Cancel();box.ToolTip=box.Text;versions[box].Text="Pending check";delay.Stop();delay.Start();};
        Loaded+=async (_,_)=>await Refresh(false);
        Closed+=(_,_)=>{delay.Stop();diagnostics?.Cancel();};
        check.Click+=async (_,_)=>await Refresh(true);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Save", IsDefault = true, MinWidth = 80, Margin = new Thickness(0,0,6,0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        actions.Children.Add(save); actions.Children.Add(cancel); root.Children.Add(actions);
        save.Click += (_, _) =>
        {
            Result = prefs with { VlcFolder = vlc.Text.Trim(), FFmpeg = ffmpeg.Text.Trim(), FFprobe = ffprobe.Text.Trim() };
            DialogResult = true;
        };
        TextBox Add(string label, string value, bool folder)
        {
            root.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0,5,0,4) });
            var dock = new DockPanel { Margin = new Thickness(0,0,0,8) };
            var browse = new Button { Content = "Browse...", Margin = new Thickness(6,0,0,0) };
            DockPanel.SetDock(browse, Dock.Right); dock.Children.Add(browse);
            var box = new TextBox { Text = value, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6) };
            box.SetResourceReference(Control.BackgroundProperty, "WindowBrush");
            box.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            box.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
            box.SetResourceReference(TextBox.CaretBrushProperty, "TextBrush");
            dock.Children.Add(box); root.Children.Add(dock);
            box.ToolTip=box.Text;
            var version=new TextBlock { Text="Not tested", Margin=new Thickness(0,0,0,8), TextWrapping=TextWrapping.Wrap };
            version.SetResourceReference(ForegroundProperty,"MutedBrush");
            versions.Add(box,version);root.Children.Add(version);
            browse.Click += (_, _) =>
            {
                if (folder)
                {
                    var picker = new OpenFolderDialog { Title = label };
                    if (Directory.Exists(box.Text)) picker.InitialDirectory = box.Text;
                    if (picker.ShowDialog(this) == true) box.Text = picker.FolderName;
                }
                else
                {
                    var picker = new OpenFileDialog { Title = label, Filter = "Executable (*.exe)|*.exe", CheckFileExists = true };
                    if (File.Exists(box.Text)) picker.InitialDirectory = Path.GetDirectoryName(box.Text);
                    if (picker.ShowDialog(this) == true) box.Text = picker.FileName;
                }
            };
            return box;
        }
    }
}
