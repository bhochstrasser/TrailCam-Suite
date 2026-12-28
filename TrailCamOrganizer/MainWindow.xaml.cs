using System.Collections.ObjectModel;
using System.Collections.Concurrent;
using System.Windows.Threading;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TrailCam.Shared;
using TrailCam.Shared.Ocr;
using TrailCam.UI;
namespace TrailCamOrganizer;

public partial class MainWindow : Window
{
    private readonly SettingsStore store;
    private AppSettings settings;
    private OrganizerPreferences configuration = new();
    private readonly ObservableCollection<ScanRow> rows = [];
    private IReadOnlyList<ScanRow> exportRows = [];
    private CancellationTokenSource? active;
    private bool closePending;
    private int okCount, total;
    private bool initialized, canProcess;
    private string lastLog = "";
    private string LogFolder => Path.Combine(Path.GetDirectoryName(store.PathName)!, "OperationLogs");
    // Report directly to a worker-safe queue instead of posting a dispatcher callback per file.
    private sealed class QueueProgress<T>(ConcurrentQueue<T> queue) : IProgress<T>
    {
        public void Report(T value) => queue.Enqueue(value);
    }
    private static string TimeText(TimeSpan time) => $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    private static string Timing(Stopwatch watch, int done, int count)
    {
        var elapsed = watch.Elapsed;
        string estimate = done >= count && count > 0 ? "00:00:00" :
            done < 3 || elapsed.TotalSeconds < 1 || count <= 0 ? "calculating…" :
            TimeText(TimeSpan.FromSeconds(Math.Min(8640000, elapsed.TotalSeconds * (count-done) / done)));
        return $"{TimeText(elapsed)} elapsed  ·  ~{estimate} remaining";
    }
    private static DispatcherTimer StartUiTimer(Action tick)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) => tick();
        timer.Start();
        return timer;
    }

    public MainWindow(SettingsStore store, SettingsLoad loaded)
    {
        this.store = store;
        settings = loaded.Settings;
        InitializeComponent();
        WindowPersistence.Restore(this, settings.Window);
        var lastNonMinimized = WindowState;
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized) lastNonMinimized = WindowState;
        };
        Closing += (_, e) =>
        {
            if (active is not null)
            {
                e.Cancel = true;
                closePending = true;
                active.Cancel();
                StatusLabel.Text = "Cancelling before closing...";
                return;
            }
            var preferences = TryPreferences();
            var placement = WindowPersistence.Capture(this, lastNonMinimized);
            var updated = settings with { Window = placement ?? settings.Window,
                Organizer = preferences ?? ((settings.Organizer ?? new OrganizerPreferences()) with { AutoScroll = AutoScrollBox.IsChecked == true }) };
            if (updated == settings) return;
            try { store.Save(updated); settings = updated; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                e.Cancel = ThemedDialog.Show(this, "Settings could not be saved. Close anyway?\n\n" + ex.Message,
                    "TrailCam Organizer", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
            }
        };

        ResultsGrid.ItemsSource = rows;
        var pref = settings.Organizer ?? new OrganizerPreferences();
        var discovered = DependencyLocator.Discover(AppKind.Organizer, AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        SourceBox.Text = pref.Source ?? "";
        DestinationBox.Text = pref.Destination ?? "";
        ActionBox.SelectedIndex = Enum.IsDefined(pref.FileAction) ? (int)pref.FileAction : 0;
        SubfolderBox.IsChecked = pref.SourceNamedSubfolder;
        configuration = pref with {
            FFmpeg = string.IsNullOrWhiteSpace(pref.FFmpeg) ? discovered[0].Location ?? "" : pref.FFmpeg,
            Tesseract = string.IsNullOrWhiteSpace(pref.Tesseract) ? discovered[1].Location ?? "" : pref.Tesseract,
            Crop = pref.Crop is { IsValid: true } ? pref.Crop : new(),
            OcrFormat = TimestampParser.ValidFormat(pref.OcrFormat) ? pref.OcrFormat : TimestampParser.DefaultFormat
        };
        configuration = configuration with { ActiveProfile = CameraProfile.MatchingName(configuration, configuration.ActiveProfile) };
        RecursiveBox.IsChecked = pref.Recursive;
        AutoScrollBox.IsChecked = pref.AutoScroll;
        WorkersBox.SelectedIndex = pref.Workers switch { 1 => 0, 2 => 1, 8 => 3, _ => 2 };
        RefreshProfile();
        ThemeButton.Content = settings.DarkMode ? "Light mode" : "Dark mode";
        initialized = true;
        ActionChanged(this, null!);
        try
        {
            if (Directory.Exists(LogFolder))
                lastLog = Directory.EnumerateFiles(LogFolder, "operations-*.csv").OrderByDescending(p => p, StringComparer.Ordinal).FirstOrDefault() ?? "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        OpenLogButton.IsEnabled = File.Exists(lastLog);
        if (loaded.Warning is not null) StatusLabel.Text = loaded.Warning;
    }

    private void BrowseSource(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose source folder" };
        if (Directory.Exists(SourceBox.Text)) dialog.InitialDirectory = SourceBox.Text;
        if (dialog.ShowDialog(this) == true) SourceBox.Text = dialog.FolderName;
    }
    private void BrowseDestination(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose destination folder" };
        if (Directory.Exists(DestinationBox.Text)) dialog.InitialDirectory = DestinationBox.Text;
        if (dialog.ShowDialog(this) == true) DestinationBox.Text = dialog.FolderName;
    }
    private void ActionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized) return;
        bool rename = ActionBox.SelectedIndex == (int)FileAction.Rename;
        DestinationFields.IsEnabled = SubfolderBox.IsEnabled = !rename;
    }
    private void ScanInputChanged(object sender, RoutedEventArgs e)
    {
        if (initialized && active is null && exportRows.Count > 0)
        {
            canProcess = false; ProcessButton.IsEnabled = false;
            StatusLabel.Text = "Source or recursive setting changed. Scan again before processing.";
        }
    }
    private void RefreshProfile()
    {
        string profile = string.IsNullOrWhiteSpace(configuration.ActiveProfile) ? "Custom settings" : configuration.ActiveProfile;
        string source = TimestampSources.Label(configuration.TimestampSource);
        ProfileSummary.Text = $"Camera profile: {profile}   ·   {source}";
        Title = $"TrailCam Organizer - {BuildInfo.OrganizerVersion} | {profile}";
    }
    private void ShowAbout(object sender, RoutedEventArgs e)
    {
        ThemedDialog.Show(this,
            $"TrailCam Organizer {BuildInfo.OrganizerVersion}\nPart of TrailCam Suite\n\n" +
            "Scan, review and organize trail camera recordings. Includes OCR timestamp recognition " +
            "and automatic recovery of supported malformed trail camera AVI files.\n\n" +
            "Designed and developed by Bryan Hochstrasser in collaboration with ChatGPT.\n" +
            "Copyright © 2026 Bryan Hochstrasser\nLicensed under the MIT License.\n\n" +
            "Built with C# / WPF and .NET 11.\nUses separately licensed FFmpeg, FFprobe and Tesseract OCR.\n\n" +
            "Project: https://github.com/bhochstrasser/TrailCam-Suite",
            "About TrailCam Organizer", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (active is not null) return;
        var dialog = new SettingsWindow(TryPreferences() ?? configuration, settings.OrganizerSettingsWindow) { Owner = this };
        bool accepted = dialog.ShowDialog() == true && dialog.Result is not null;
        var updated = settings with
        {
            OrganizerSettingsWindow = dialog.SavedPlacement ?? settings.OrganizerSettingsWindow,
            // Geometry belongs to the UI, not to the staged profile edits.
            Organizer = accepted ? dialog.Result : settings.Organizer
        };
        if (updated == settings) return;
        try
        {
            store.Save(updated);
            settings = updated;
            if (accepted)
            {
                configuration = dialog.Result!;
                RefreshProfile();
                canProcess = false; ProcessButton.IsEnabled = false;
                StatusLabel.Text = "Camera and OCR settings saved. Scan again before processing.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusLabel.Text = "Settings not saved: " + ex.Message; }
    }

    private OrganizerPreferences? TryPreferences() => configuration with {
        Source = SourceBox.Text.Trim(), Recursive = RecursiveBox.IsChecked == true,
        Destination = DestinationBox.Text.Trim(), FileAction = (FileAction)Math.Max(0, ActionBox.SelectedIndex),
        SourceNamedSubfolder = SubfolderBox.IsChecked == true,
        AutoScroll = AutoScrollBox.IsChecked == true, Workers = 1 << Math.Max(0, WorkersBox.SelectedIndex)
    };
    private OrganizerPreferences ReadOptions(bool requireFolder)
    {
        var pref = TryPreferences()!;
        if (requireFolder && (!Path.IsPathFullyQualified(pref.Source) || !Directory.Exists(pref.Source)))
            throw new DirectoryNotFoundException("Choose an existing source folder.");
        static bool Exists(string path) => Path.IsPathFullyQualified(path) && File.Exists(path);
        if (TimestampSources.UsesOcr(pref.TimestampSource))
        {
            if (!pref.Crop.IsValid || !TimestampParser.ValidFormat(pref.OcrFormat))
                throw new ArgumentException("Invalid OCR crop or format. Review Settings.");
            if (!Exists(pref.FFmpeg) || !Exists(pref.Tesseract))
                throw new FileNotFoundException("Select existing FFmpeg and Tesseract executables in Settings.");
        }
        if (TimestampSources.UsesMetadata(pref.TimestampSource) && !Exists(pref.ProbePath))
            throw new FileNotFoundException("Select an existing FFprobe executable in Settings.");
        return pref;
    }
    private void ToggleTheme(object sender, RoutedEventArgs e)
    {
        var updated = settings with { DarkMode = !settings.DarkMode };
        try
        {
            store.Save(updated);
            ThemeManager.Apply(updated.DarkMode);
            settings = updated;
            ThemeButton.Content = settings.DarkMode ? "Light mode" : "Dark mode";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusLabel.Text = "Theme not saved: " + ex.Message; }
    }
    private CancellationTokenSource BeginOperation()
    {
        active = new();
        Inputs.IsEnabled = ScanButton.IsEnabled = CsvButton.IsEnabled = false;
        ProcessButton.IsEnabled = OpenDestinationButton.IsEnabled = OpenLogButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        return active;
    }
    private void EndOperation(CancellationTokenSource session)
    {
        active = null;
        session.Dispose();
        Inputs.IsEnabled = ScanButton.IsEnabled = true;
        CsvButton.IsEnabled = exportRows.Count > 0;
        ProcessButton.IsEnabled = canProcess; OpenDestinationButton.IsEnabled = true;
        OpenLogButton.IsEnabled = File.Exists(lastLog);
        CancelButton.IsEnabled = false;
        ScanProgressBar.IsIndeterminate = false;
        if (closePending)
        {
            closePending = false;
            Dispatcher.BeginInvoke(new Action(Close));
        }
    }
    private void Cancel(object sender, RoutedEventArgs e)
    {
        if (active is null) return;
        active.Cancel();
        CancelButton.IsEnabled = false;
        StatusLabel.Text = "Cancelling...";
    }
    private async void Scan(object sender, RoutedEventArgs e)
    {
        if (active != null) return;
        OrganizerPreferences options;
        try { options = ReadOptions(true); }
        catch (Exception ex) { StatusLabel.Text = ex.Message; return; }
        var session = BeginOperation();
        canProcess = false; rows.Clear(); exportRows = []; okCount = total = 0;
        ScanProgressBar.Value = 0;
        ScanProgressBar.IsIndeterminate = true;
        ScanSummary.Text = "Checking tools...";
        StatusLabel.Text = "Checking selected timestamp source dependencies...";
        StatusLabel.ToolTip = null;
        DispatcherTimer? timer = null;
        var wallTime = Stopwatch.StartNew();
        var scanTime = new Stopwatch();
        var queue = new ConcurrentQueue<ScanProgress>();
        void Drain()
        {
            ScanRow? newest = null;
            while (queue.TryDequeue(out var update))
            {
                total = update.Total;
                if (update.Row is { } row)
                {
                    rows.Add(row);
                    if (row.Ocr.Ok) okCount++;
                    newest = row;
                }
            }
            if (newest != null && AutoScrollBox.IsChecked == true) ResultsGrid.ScrollIntoView(newest);
            if (total > 0)
            {
                ScanProgressBar.IsIndeterminate = false;
                ScanProgressBar.Maximum = Math.Max(1, total);
                ScanProgressBar.Value = rows.Count;
                ScanSummary.Text = $"{rows.Count:N0} / {total:N0}  •  {okCount:N0} OK  •  {rows.Count-okCount:N0} failed  •  {Timing(scanTime, rows.Count, total)}";
            }
        }
        try
        {
            string tools = await new OcrEngine(options).TestDependenciesAsync(session.Token);
            StatusLabel.ToolTip = tools;
            ScanSummary.Text = "Finding MP4 and AVI files...";
            StatusLabel.Text = $"Scanning with {options.Workers} worker(s) · {TimestampSources.Label(options.TimestampSource)} · dependencies verified";
            scanTime.Start();
            timer = StartUiTimer(Drain);
            var result = await BatchScanner.ScanAsync(options, new QueueProgress<ScanProgress>(queue), session.Token);
            timer.Stop();
            // Mark the final rows as authoritative before any late progress callbacks.
            active = null;
            exportRows = result.Rows;
            canProcess = !result.Cancelled && result.Rows.Any(r => r.Ocr.Ok);
            rows.Clear();
            foreach (var row in result.Rows) rows.Add(row);
            if (AutoScrollBox.IsChecked == true && rows.Count > 0)
                ResultsGrid.ScrollIntoView(rows[^1]);
            okCount = result.Rows.Count(r => r.Ocr.Ok);
            ScanProgressBar.Maximum = Math.Max(1, result.Total);
            ScanProgressBar.Value = rows.Count;
            ScanSummary.Text = $"{rows.Count:N0} / {result.Total:N0}  •  {okCount:N0} OK  •  {rows.Count-okCount:N0} failed  •  {rows.Count(r => r.DuplicateProposedName):N0} duplicate-name rows";
            StatusLabel.Text = (result.Cancelled ? "Cancelled" : "Scan complete") +
                $" · {TimeText(result.Elapsed)} scan · {TimeText(wallTime.Elapsed)} total · dependencies verified · original recordings unchanged";
        }
        catch (OperationCanceledException) { StatusLabel.Text = "Scan cancelled before OCR started."; ScanSummary.Text = "No recordings scanned"; }
        catch (Exception ex)
        {
            timer?.Stop(); Drain();
            active = null;
            exportRows = BatchScanner.Order(rows);
            rows.Clear(); foreach (var row in exportRows) rows.Add(row);
            StatusLabel.Text = "Scan stopped: " + ex.Message;
            ScanSummary.Text = $"{rows.Count:N0} completed before error";
        }
        finally { timer?.Stop(); EndOperation(session); }
    }
    private async void ProcessFiles(object sender, RoutedEventArgs e)
    {
        if (active is not null || !canProcess) return;
        FilePlan plan;
        try { plan = FileOperations.Plan(TryPreferences()!, exportRows); }
        catch (Exception ex) { StatusLabel.Text = ex.Message; return; }
        int eligible = plan.Items.Count(i => i.Skip.Length == 0);
        string action = plan.Action.ToString();
        string target = plan.Action == FileAction.Rename ? "Original recording folders" : plan.Destination;
        string warning = plan.Action == FileAction.Copy ? "Original recordings remain untouched." :
            "Original paths may change. Existing video projects may lose access to their clips.";
        string prompt = $"{action} {eligible:N0} recording(s)?\n\nTarget: {target}\n" +
            $"{plan.Items.Count-eligible:N0} row(s) will be skipped.\n\n{warning}\n" +
            "Existing targets are never overwritten. Conflicting duplicate targets are skipped.";
        int recoveries = plan.Items.Count(i => i.Skip.Length == 0 && i.Row.Ocr.RecoveredAvi);
        if (recoveries > 0) prompt += $"\n\n{recoveries:N0} AVI recording(s) will be recovered to MP4 without re-encoding; original AVIs retained.";
        if (eligible == 0) prompt += "\n\nNo eligible recordings; generate a log of skipped rows?";
        if (ThemedDialog.Show(this, prompt, "Confirm file operation", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var session = BeginOperation();
        canProcess = false;
        ScanProgressBar.Maximum = Math.Max(1, plan.Items.Count);
        ScanProgressBar.Value = 0;
        ScanSummary.Text = $"0 / {plan.Items.Count:N0} processed";
        StatusLabel.Text = action + " in progress...";
        var processTime = Stopwatch.StartNew();
        DispatcherTimer? timer = null;
        var queue = new ConcurrentQueue<FileOperationProgress>();
        int reviewed = 0;
        void Drain()
        {
            ScanRow? latest = null;
            while (queue.TryDequeue(out var update))
            {
                rows[update.Index] = update.Row;
                reviewed = update.Index + 1; latest = update.Row;
            }
            if (latest != null && AutoScrollBox.IsChecked == true) ResultsGrid.ScrollIntoView(latest);
            ScanProgressBar.Value = reviewed;
            ScanSummary.Text = $"{reviewed:N0} / {plan.Items.Count:N0} reviewed  •  {Timing(processTime, reviewed, plan.Items.Count)}";
        }
        try
        {
            string log = Path.Combine(LogFolder, $"operations-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.csv");
            timer = StartUiTimer(Drain);
            var result = await Task.Run(() => FileOperations.ExecuteAsync(plan, log, new QueueProgress<FileOperationProgress>(queue), session.Token));
            timer.Stop();
            active = null;
            if (result.LogPath.Length > 0) lastLog = result.LogPath;
            rows.Clear(); foreach (var row in result.Rows) rows.Add(row);
            int done = result.Rows.Count(r => r.Operation is "Copied" or "Moved" or "Renamed" or "Recovered MP4");
            int skipped = result.Rows.Count(r => r.Operation.StartsWith("Skipped") || r.Operation == "Already named");
            int failed = result.Rows.Count(r => r.Operation.StartsWith("Failed") || r.Operation.StartsWith("Copied;"));
            int pending = result.Rows.Count - done - skipped - failed;
            ScanProgressBar.Value = Math.Max(0, result.Rows.Count-pending);
            ScanSummary.Text = $"{done:N0} completed  •  {skipped:N0} skipped  •  {failed:N0} attention  •  {pending:N0} not completed  •  {TimeText(processTime.Elapsed)} elapsed";
            StatusLabel.Text = result.Error.Length > 0 ? "Stopped: " + result.Error + " — check log before retrying." :
                (result.Cancelled ? "Cancelled" : "Processing finished") + " — review operation results and log. Rescan before processing again.";
        }
        catch (Exception ex) { StatusLabel.Text = "Operation stopped: " + ex.Message + " — check log."; }
        finally { timer?.Stop(); EndOperation(session); }
    }
    private void OpenDestination(object sender, RoutedEventArgs e)
    {
        try
        {
            var options = TryPreferences()!;
            string path = FileOperations.EffectiveDestination(options);
            if (!Directory.Exists(path) && options.FileAction != FileAction.Rename) path = options.Destination;
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Folder not found.");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { StatusLabel.Text = "Cannot open folder: " + ex.Message; }
    }
    private void OpenLog(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(lastLog)) throw new FileNotFoundException("Operation log not found.");
            Process.Start(new ProcessStartInfo(lastLog) { UseShellExecute = true });
        }
        catch (Exception ex) { StatusLabel.Text = "Cannot open log: " + ex.Message; }
    }
    private void ExportCsv(object sender, RoutedEventArgs e)
    {
        if (exportRows.Count == 0) return;
        var dialog = new SaveFileDialog { Title = "Export scan results", Filter = "CSV files (*.csv)|*.csv",
            DefaultExt = ".csv", AddExtension = true, FileName = "TrailCam-Scan-Results.csv", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != true) return;
        try { ScanCsv.Write(dialog.FileName, exportRows); StatusLabel.Text = "CSV saved: " + dialog.FileName; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { StatusLabel.Text = "CSV export failed: " + ex.Message; }
    }
}
