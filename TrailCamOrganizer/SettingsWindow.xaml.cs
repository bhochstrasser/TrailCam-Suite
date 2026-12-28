using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using TrailCam.Shared;
using TrailCam.Shared.Ocr;
using TrailCam.UI;
namespace TrailCamOrganizer;

public partial class SettingsWindow : Window
{
    private readonly OrganizerPreferences original;
    private readonly List<CameraProfile> profiles;
    private string testVideo;
    private string selectedPreviewVideo;
    private string activeProfile;
    private CancellationTokenSource? busy, diagnostics;
    private readonly System.Windows.Threading.DispatcherTimer dependencyDelay=new() { Interval=TimeSpan.FromMilliseconds(450) };
    private bool writingCrop, dragged, refreshingProfiles;
    private CropRegion dragInitial = new();
    private CropHandle dragHandle;
    private (int X, int Y) dragStart;
    public OrganizerPreferences? Result { get; private set; }
    public WindowPlacement? SavedPlacement { get; private set; }

    public SettingsWindow(OrganizerPreferences configuration, WindowPlacement? placement)
    {
        original = configuration;
        profiles = (configuration.Profiles ?? []).Where(p => p is { IsValid: true })
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        activeProfile = configuration.ActiveProfile ?? "";
        testVideo = configuration.TestVideo ?? "";
        selectedPreviewVideo = testVideo;
        InitializeComponent();
        WindowPersistence.Restore(this, placement);
        var lastNonMinimized = WindowState;
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized) lastNonMinimized = WindowState;
        };
        FfBox.Text = configuration.FFmpeg ?? "";
        TessBox.Text = configuration.Tesseract ?? "";
        ProbeBox.Text = configuration.FFprobe ?? "";
        var bundle=DependencyLocator.Bundled(AppKind.Organizer,AppContext.BaseDirectory);
        BundledToolsButton.IsEnabled=bundle.All(d=>d.Located)&&File.Exists(DependencyLocator.ProbeFor(bundle[0].Location??"",""));
        BundledToolsButton.ToolTip=BundledToolsButton.IsEnabled?"Use the shared Tools folder; save to apply.":"Bundled FFmpeg, FFprobe and Tesseract are not all present.";
        foreach(var box in new[]{FfBox,TessBox,ProbeBox})
        {
            box.ToolTip=box.Text;
            box.TextChanged+=(_,_)=>{diagnostics?.Cancel();box.ToolTip=box.Text;FfVersion.Text=TessVersion.Text=ProbeVersion.Text="Pending check";ProbeAutoPath.Visibility=Visibility.Collapsed;dependencyDelay.Stop();dependencyDelay.Start();};
        }
        dependencyDelay.Tick+=async (_,_)=>{dependencyDelay.Stop();await RefreshDependencies(false);};
        Loaded+=async (_,_)=>await RefreshDependencies(false);
        Closed+=(_,_)=>{dependencyDelay.Stop();diagnostics?.Cancel();};
        ApplyCamera(CameraProfile.Capture(activeProfile, configuration));
        RefreshProfiles(activeProfile);
        ProfileName.Text = activeProfile;
        if (!string.IsNullOrWhiteSpace(testVideo)) { VideoLabel.Text = "Saved: " + testVideo; VideoLabel.ToolTip = testVideo; }
        Closing += (_, e) =>
        {
            if (busy is not null)
            {
                e.Cancel = true;
                busy.Cancel();
                Status.Text = "Cancelling operation. Close again when it finishes.";
                return;
            }
            if (!e.Cancel)
                SavedPlacement = WindowPersistence.Capture(this, lastNonMinimized);
        };
    }

    private void UseBundledTools(object sender,RoutedEventArgs e)
    {
        var bundle=DependencyLocator.Bundled(AppKind.Organizer,AppContext.BaseDirectory);
        if(!bundle.All(d=>d.Located))return;
        string probe=DependencyLocator.ProbeFor(bundle[0].Location!,"");
        if(!File.Exists(probe))return;
        FfBox.Text=bundle[0].Location!;TessBox.Text=bundle[1].Location!;ProbeBox.Text=probe;
        Status.Text="Bundled tools selected. Save to apply.";
    }
    private void BrowseExe(TextBox box, string title)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = "Executables (*.exe)|*.exe", CheckFileExists = true };
        if (File.Exists(box.Text)) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(box.Text);
        if (dialog.ShowDialog(this) == true) box.Text = dialog.FileName;
    }
    private void BrowseFf(object s, RoutedEventArgs e) => BrowseExe(FfBox, "Choose ffmpeg.exe");
    private void BrowseTess(object s, RoutedEventArgs e) => BrowseExe(TessBox, "Choose tesseract.exe");
    private void BrowseProbe(object s, RoutedEventArgs e) => BrowseExe(ProbeBox, "Choose ffprobe.exe");

    private void RefreshProfiles(string? select)
    {
        // Populating the list on open/save/delete must never replace staged OCR fields.
        refreshingProfiles = true;
        try
        {
            ProfileBox.ItemsSource = profiles.Select(p => p.Name).ToArray();
            ProfileBox.SelectedItem = profiles.FirstOrDefault(p => string.Equals(p.Name, select, StringComparison.OrdinalIgnoreCase))?.Name;
        }
        finally { refreshingProfiles = false; }
    }
    private void ProfileSelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (refreshingProfiles || !IsLoaded || busy is not null) return;
        if (SelectedProfile() is { } p) StageProfile(p);
    }
    private CameraProfile? SelectedProfile() => ProfileBox.SelectedItem is string name
        ? profiles.FirstOrDefault(p => p.Name == name) : null;
    private void LoadProfile(object s, RoutedEventArgs e)
    {
        if (SelectedProfile() is not { } p) { Status.Text = "Select a camera profile."; return; }
        StageProfile(p);
    }
    private void StageProfile(CameraProfile p)
    {
        ApplyCamera(p);
        ProfileName.Text = activeProfile = p.Name;
        ClearPreview();
        Status.Text = $"Selected profile: {p.Name}. Select Save to apply, or Cancel to discard.";
    }
    private void ApplyCamera(CameraProfile p)
    {
        SourceTypeBox.SelectedIndex = Enum.IsDefined(p.TimestampSource) ? (int)p.TimestampSource : 0;
        FormatPresets.SelectedIndex = -1;
        FormatBox.Text = TimestampParser.ValidFormat(p.OcrFormat) ? p.OcrFormat : TimestampParser.DefaultFormat;
        ZoneBox.SelectedIndex = Enum.IsDefined(p.MetadataZone) ? (int)p.MetadataZone : 0;
        OffsetBox.Text = p.OffsetMinutes.ToString(CultureInfo.InvariantCulture);
        SetCrop(p.Crop is { IsValid: true } ? p.Crop : new());
        ZoneChanged(this, null!);
    }
    private void SaveProfile(object s, RoutedEventArgs e)
    {
        try
        {
            string name = ProfileName.Text.Trim();
            var current = CameraProfile.Capture(name, ReadConfiguration());
            if (!current.IsValid) throw new ArgumentException("Enter a valid profile name (1–100 characters) and settings.");
            int existing = profiles.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0 && ThemedDialog.Show(this, $"Replace the saved profile '{profiles[existing].Name}'?",
                "Save profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (existing >= 0) profiles[existing] = current; else profiles.Add(current);
            activeProfile = name;
            RefreshProfiles(name);
            ProfileName.Text = name;
            Status.Text = $"Profile staged: {name}. Select Save to commit.";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void DeleteProfile(object s, RoutedEventArgs e)
    {
        if (SelectedProfile() is not { } p) { Status.Text = "Select a profile to delete."; return; }
        if (ThemedDialog.Show(this, $"Delete profile '{p.Name}'?", "Delete profile", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        profiles.Remove(p);
        if (activeProfile == p.Name) activeProfile = "";
        RefreshProfiles(null);
        ProfileName.Text = "";
        Status.Text = "Profile deletion staged. Select Save to commit.";
    }

    private void FormatSelected(object s, SelectionChangedEventArgs e)
    {
        if (FormatBox is not null && FormatPresets.SelectedItem is ComboBoxItem item) FormatBox.Text = item.Content?.ToString() ?? TimestampParser.DefaultFormat;
    }
    private void RecognitionTextChanged(object s, TextChangedEventArgs e) { if (IsLoaded) ClearPreview(); }
    private void SourceTypeChanged(object s, SelectionChangedEventArgs e) { if (IsLoaded) ClearPreview(); }
    private void ZoneChanged(object s, SelectionChangedEventArgs e)
    {
        if (OffsetBox is not null) OffsetBox.IsEnabled = ZoneBox.SelectedIndex == (int)MetadataZone.FixedOffset;
        if (IsLoaded) ClearPreview();
    }

    private CropRegion? ReadCrop()
    {
        static bool Number(TextBox box, out int n) => int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
        if (CropX is null || CropY is null || CropWidth is null || CropHeight is null || CropThreshold is null) return null;
        if (!Number(CropX, out int x) || !Number(CropY, out int y) || !Number(CropWidth, out int w) ||
            !Number(CropHeight, out int h) || !Number(CropThreshold, out int t)) return null;
        var crop = new CropRegion(x, y, w, h, t);
        return crop.IsValid ? crop : null;
    }
    private void SetCrop(CropRegion p)
    {
        writingCrop = true;
        CropX.Text = p.X.ToString(CultureInfo.InvariantCulture);
        CropY.Text = p.Y.ToString(CultureInfo.InvariantCulture);
        CropWidth.Text = p.Width.ToString(CultureInfo.InvariantCulture);
        CropHeight.Text = p.Height.ToString(CultureInfo.InvariantCulture);
        CropThreshold.Text = p.Threshold.ToString(CultureInfo.InvariantCulture);
        writingCrop = false;
        DrawCrop();
        ClearPreview();
    }
    private void ResetCrop(object s, RoutedEventArgs e) => SetCrop(new());
    private void CropTextChanged(object s, TextChangedEventArgs e)
    { if (!writingCrop && IsLoaded) { DrawCrop(); ClearPreview(); } }
    // Raw frame loading and OCR preview must both see unsaved edits to these controls.
    // Do not require valid OCR crop/format merely to load a calibration frame.
    private OrganizerPreferences ReadMediaOptions() => original with {
        FFmpeg = FfBox.Text.Trim(), FFprobe = ProbeBox.Text.Trim(), Tesseract = TessBox.Text.Trim()
    };

    private OrganizerPreferences ReadConfiguration()
    {
        var crop = ReadCrop() ?? throw new ArgumentException("Enter a valid crop rectangle and threshold (0–255).");
        string format = FormatBox.Text.Trim();
        if (!TimestampParser.ValidFormat(format)) throw new ArgumentException("OCR format must contain a full year, month, day, hour, minute and second (12-hour time requires tt).");
        if (!int.TryParse(OffsetBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int offset) || offset is < -840 or > 840)
            throw new ArgumentException("Metadata offset must be between -840 and 840 minutes.");
        var p = ReadMediaOptions() with {
            Crop = crop, TimestampSource = (TimestampSource)Math.Max(0, SourceTypeBox.SelectedIndex),
            MetadataZone = (MetadataZone)Math.Max(0, ZoneBox.SelectedIndex), OcrFormat = format, OffsetMinutes = offset,
            Profiles = profiles.ToArray(), TestVideo = testVideo
        };
        // The active label reflects a saved camera only if all profile fields still match.
        return p with { ActiveProfile = CameraProfile.MatchingName(p, activeProfile) };
    }
    private void Save(object s, RoutedEventArgs e)
    {
        if (busy is not null) return;
        try { Result = ReadConfiguration(); DialogResult = true; }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void Cancel(object s, RoutedEventArgs e)
    {
        if (busy is not null) { busy.Cancel(); Status.Text = "Cancelling..."; return; }
        DialogResult = false;
    }

    private async Task Run(Func<CancellationToken, Task> action)
    {
        if (busy is not null) return;
        var session = new CancellationTokenSource();
        busy = session;
        SettingsControls.IsEnabled = SaveButton.IsEnabled = false;
        CancelButton.Content = "Cancel operation";
        try { await action(session.Token); }
        catch (OperationCanceledException) { Status.Text = "Operation cancelled."; }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            busy = null; session.Dispose();
            SettingsControls.IsEnabled = SaveButton.IsEnabled = true;
            CancelButton.Content = "Cancel";
        }
    }
    private async Task RefreshDependencies(bool explicitTest)
    {
        dependencyDelay.Stop();diagnostics?.Cancel();
        using var cts=new CancellationTokenSource();diagnostics=cts;
        FfVersion.Text=TessVersion.Text=ProbeVersion.Text="Checking...";
        try
        {
            string ff=FfBox.Text.Trim(), tess=TessBox.Text.Trim();
            string probe=(new OrganizerPreferences { FFmpeg=ff,FFprobe=ProbeBox.Text.Trim() }).ProbePath;
            bool autoProbe=string.IsNullOrWhiteSpace(ProbeBox.Text);
            ProbeBox.ToolTip=autoProbe?"Auto: "+probe:probe;
            ProbeAutoPath.Text=probe;
            ProbeAutoPath.ToolTip=probe;
            ProbeAutoPath.Visibility=autoProbe&&!string.IsNullOrWhiteSpace(probe)?Visibility.Visible:Visibility.Collapsed;
            var f=DependencyDiagnostics.Executable(ff,false,cts.Token);
            var t=DependencyDiagnostics.Executable(tess,true,cts.Token);
            var p=DependencyDiagnostics.Executable(probe,false,cts.Token);
            await Task.WhenAll(f,t,p);
            if(cts.IsCancellationRequested)return;
            FfVersion.Text=f.Result.Detail;FfVersion.ToolTip=ff+"\n"+f.Result.Detail;
            TessVersion.Text=t.Result.Detail;TessVersion.ToolTip=tess+"\n"+t.Result.Detail;
            ProbeVersion.Text=(autoProbe?"Auto: ":"")+p.Result.Detail;
            ProbeVersion.ToolTip=probe+"\n"+p.Result.Detail;
            if(explicitTest)Status.Text=f.Result.Ready&&t.Result.Ready&&p.Result.Ready?"All dependencies tested successfully.":"One or more dependencies need attention.";
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!cts.IsCancellationRequested){ProbeVersion.Text="Could not resolve dependency path";if(explicitTest)Status.Text=ex.Message;}}
        finally{if(ReferenceEquals(diagnostics,cts))diagnostics=null;}
    }
    private async void TestDependencies(object s,RoutedEventArgs e)=>await RefreshDependencies(true);
    private async void LoadTestVideo(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select test video", Filter = "Video files (*.mp4;*.avi;*.mov;*.mkv)|*.mp4;*.avi;*.mov;*.mkv|All files (*.*)|*.*", CheckFileExists = true };
        if (File.Exists(selectedPreviewVideo)) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(selectedPreviewVideo);
        if (dialog.ShowDialog(this) != true) return;
        await ReadVideo(dialog.FileName);
    }
    private async void ReloadVideo(object s, RoutedEventArgs e)
    {
        if (!File.Exists(selectedPreviewVideo)) { Status.Text = "Load an existing test video."; return; }
        await ReadVideo(selectedPreviewVideo);
    }
    private Task ReadVideo(string file) => Run(async token =>
    {
        selectedPreviewVideo = file;
        Status.Text = "Extracting first frame...";
        // Clear stale images and retain the selected path for retry if the decoding fails.
        RawFrame.Source = null;
        ClearPreview();
        DrawCrop();
        FramePlaceholder.Text = "Extracting first frame...";
        FramePlaceholder.Visibility = Visibility.Visible;
        VideoLabel.Text = System.IO.Path.GetFileName(file) + " · loading";
        VideoLabel.ToolTip = file;
        var options = ReadMediaOptions();
        VideoFrame frame;
        try { frame = await new OcrEngine(options).LoadFrameAsync(file, token); }
        catch
        {
            VideoLabel.Text = System.IO.Path.GetFileName(file) + " · preview unavailable";
            FramePlaceholder.Text = "Preview unavailable. Review the status below and retry.";
            throw;
        }
        token.ThrowIfCancellationRequested();
        var image = Bitmap(frame.Image);
        RawFrame.Source = image;
        testVideo = file;
        FramePlaceholder.Visibility = Visibility.Collapsed;
        VideoLabel.Text = $"{System.IO.Path.GetFileName(file)} · {image.PixelWidth} × {image.PixelHeight}" +
            (frame.RecoveredAvi ? " · AVI recovery verified" : "");
        VideoLabel.ToolTip = file;
        ClearPreview();
        DrawCrop();
        Status.Text = frame.RecoveredAvi ? "Recovered AVI preview loaded. Adjust the timestamp region; original unchanged." : "First frame loaded. Adjust the timestamp region.";
    });
    private static BitmapImage Bitmap(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze();
        return image;
    }
    private void ClearPreview()
    {
        if (EnhancedFrame is null) return;
        EnhancedFrame.Source = null;
        OcrOutput.Text = MetadataOutput.Text = ComparisonOutput.Text = "";
    }
    private string ExistingVideo() => File.Exists(selectedPreviewVideo) ? selectedPreviewVideo : throw new FileNotFoundException("Load a test video first.");
    private static string Label(OcrResult result) => result.Ok ? result.Timestamp : result.Error;
    private async void PreviewOcr(object s, RoutedEventArgs e) => await Run(async token =>
    {
        Status.Text = "Running OCR...";
        var options = ReadConfiguration();
        ClearPreview();
        var preview = await new OcrEngine(options).PreviewAsync(ExistingVideo(), token);
        EnhancedFrame.Source = Bitmap(preview.Image);
        OcrOutput.Text = $"OCR: {Label(preview.Result)}" + (preview.RawText.Length == 0 ? "" : $"  |  Raw: {preview.RawText}");
        Status.Text = preview.Result.Ok ? (preview.Result.RecoveredAvi ? "AVI recovery verified; OCR recognized timestamp." : "OCR recognized timestamp.") : "Review the crop and format.";
    });
    private async void Compare(object s, RoutedEventArgs e) => await Run(async token =>
    {
        Status.Text = "Comparing OCR with metadata...";
        var options = ReadConfiguration();
        string file = ExistingVideo();
        ClearPreview();
        OcrResult ocr;
        try
        {
            var preview = await new OcrEngine(options).PreviewAsync(file, token);
            EnhancedFrame.Source = Bitmap(preview.Image);
            ocr = preview.Result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { ocr = OcrResult.Failed(ex.Message) with { Source = "OCR" }; }
        var metadata = await MetadataTimestamp.ReadAsync(file, options, token);
        OcrOutput.Text = "OCR: " + Label(ocr);
        MetadataOutput.Text = "Metadata: " + Label(metadata);
        if (ocr.Ok && metadata.Ok &&
            DateTime.TryParseExact(ocr.Timestamp, TimestampParser.DefaultFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var a) &&
            DateTime.TryParseExact(metadata.Timestamp, TimestampParser.DefaultFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var b))
            ComparisonOutput.Text = b == a ? "Timestamps match." : $"Metadata minus OCR: {(b - a).TotalSeconds:+0;-0;0} seconds";
        else ComparisonOutput.Text = "Both sources must succeed for a difference.";
        var created = TimestampSources.ReadFilesystem(file, TimestampSource.Created, token);
        var modified = TimestampSources.ReadFilesystem(file, TimestampSource.Modified, token);
        Status.Text = "Comparison complete.";
        var report = new ComparisonWindow(TimestampSources.ComparisonReport(file, ocr, metadata, created, modified)) { Owner = this };
        report.ShowDialog();
    });

    private Rect FrameRect()
    {
        if (RawFrame?.Source is not BitmapSource image || CropCanvas is null || CropCanvas.ActualWidth <= 0 || CropCanvas.ActualHeight <= 0)
            return Rect.Empty;
        double scale = Math.Min(CropCanvas.ActualWidth / image.PixelWidth, CropCanvas.ActualHeight / image.PixelHeight);
        double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
        return new Rect((CropCanvas.ActualWidth - w) / 2, (CropCanvas.ActualHeight - h) / 2, w, h);
    }
    private Rect CropRect(CropRegion r, Rect frame, BitmapSource image) =>
        new(frame.X + r.X * frame.Width / image.PixelWidth, frame.Y + r.Y * frame.Height / image.PixelHeight,
            r.Width * frame.Width / image.PixelWidth, r.Height * frame.Height / image.PixelHeight);
    private static (CropHandle Handle, Point Point)[] Handles(Rect r) =>
        [(CropHandle.TopLeft, r.TopLeft), (CropHandle.Top, new(r.Left + r.Width/2, r.Top)), (CropHandle.TopRight, r.TopRight),
         (CropHandle.Right, new(r.Right, r.Top + r.Height/2)), (CropHandle.BottomRight, r.BottomRight),
         (CropHandle.Bottom, new(r.Left + r.Width/2, r.Bottom)), (CropHandle.BottomLeft, r.BottomLeft),
         (CropHandle.Left, new(r.Left, r.Top + r.Height/2))];

    private void DrawCrop()
    {
        if (CropCanvas is null) return;
        CropCanvas.Children.Clear();
        var frame = FrameRect();
        if (frame.IsEmpty || RawFrame.Source is not BitmapSource image || ReadCrop() is not { } crop) return;
        var r = CropRect(crop, frame, image);
        if (!r.IntersectsWith(frame)) return;
        var box = new Rectangle { Width = r.Width, Height = r.Height, StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(30, 100, 210, 150)), IsHitTestVisible = false };
        box.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
        Canvas.SetLeft(box, r.X); Canvas.SetTop(box, r.Y); CropCanvas.Children.Add(box);
        foreach (var (_, point) in Handles(r))
        {
            var handle = new Rectangle { Width = 9, Height = 9, Stroke = Brushes.Black, StrokeThickness = 1, IsHitTestVisible = false };
            handle.SetResourceReference(Shape.FillProperty, "AccentBrush");
            Canvas.SetLeft(handle, point.X - 4.5); Canvas.SetTop(handle, point.Y - 4.5); CropCanvas.Children.Add(handle);
        }
    }
    private void PreviewSizeChanged(object s, SizeChangedEventArgs e) { if (IsLoaded) DrawCrop(); }
    private (int X, int Y) Pixel(Point point, Rect frame, BitmapSource image) =>
        ((int)Math.Round(Math.Clamp((point.X - frame.X) / frame.Width, 0, 1) * image.PixelWidth),
         (int)Math.Round(Math.Clamp((point.Y - frame.Y) / frame.Height, 0, 1) * image.PixelHeight));
    private void CropDown(object s, MouseButtonEventArgs e)
    {
        var frame = FrameRect();
        if (frame.IsEmpty || RawFrame.Source is not BitmapSource image || image.PixelWidth < 2 || image.PixelHeight < 2) return;
        Point point = e.GetPosition(CropCanvas);
        if (!frame.Contains(point)) return;
        dragInitial = ReadCrop() ?? new();
        dragStart = Pixel(point, frame, image);
        var r = CropRect(dragInitial, frame, image);
        dragHandle = r.Contains(point) ? CropHandle.Move : CropHandle.New;
        var candidates = Handles(r).Where(h => (h.Point - point).Length <= 10).OrderBy(h => (h.Point - point).Length).ToArray();
        if (candidates.Length > 0) dragHandle = candidates[0].Handle;
        if (dragInitial != CropGeometry.Clamp(dragInitial, image.PixelWidth, image.PixelHeight)) dragHandle = CropHandle.New;
        CropCanvas.Focus();
        dragged = CropCanvas.CaptureMouse();
        e.Handled = true;
    }
    private void CropMove(object s, MouseEventArgs e)
    {
        if (!dragged || RawFrame.Source is not BitmapSource image) return;
        var frame = FrameRect(); if (frame.IsEmpty) return;
        var end = Pixel(e.GetPosition(CropCanvas), frame, image);
        if (end == dragStart && dragHandle == CropHandle.New) return;
        SetCrop(CropGeometry.Drag(dragInitial, dragHandle, dragStart.X, dragStart.Y,
            end.X, end.Y, image.PixelWidth, image.PixelHeight));
    }
    private void CropUp(object s, MouseButtonEventArgs e)
    { if (dragged) { CropMove(s, e); dragged = false; CropCanvas.ReleaseMouseCapture(); e.Handled = true; } }
    private void CropLostCapture(object s, MouseEventArgs e) => dragged = false;
    private void CropKey(object s, KeyEventArgs e)
    {
        if (RawFrame.Source is not BitmapSource image || ReadCrop() is not { } crop || image.PixelWidth < 2 || image.PixelHeight < 2) return;
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        var (dx, dy) = e.Key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), Key.Down => (0, step), _ => (0,0) };
        if (dx == 0 && dy == 0) return;
        SetCrop(CropGeometry.Drag(crop, CropHandle.Move, 0, 0, dx, dy, image.PixelWidth, image.PixelHeight));
        e.Handled = true;
    }
}
