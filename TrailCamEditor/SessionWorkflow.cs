using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TrailCam.Shared;
using TrailCam.Shared.Editor;
using TrailCam.UI;

namespace TrailCamEditor;

public partial class MainWindow
{
    private string? sessionPath;
    private SourceFingerprint? sessionFileFingerprint;
    private int sessionFormat;
    private bool sessionDirty, loadingSession, restoringSessionPosition;
    private LegacyRenderOptions renderOptions = new();
    private readonly Dictionary<string, SourceFingerprint> sourceFingerprints = new(ReviewQueue.Paths);
    private readonly HashSet<string> restoredPlanPaths = new(ReviewQueue.Paths);
    // Per-recording viewing positions are deliberately session-local; the legacy
    // file still stores just the active recording's playhead.
    private readonly Dictionary<string, long> recordingPositions = new(ReviewQueue.Paths);
    private (string Path, long Position)? sessionResume;

    private void RememberRecordingPosition(string path)
    {
        // A rapid change of selection may happen before VLC finishes opening.
        // Preserve the queued target instead of replacing it with the reset clock.
        if (historyResume is { } historyTarget && ReviewQueue.Paths.Equals(historyTarget.Path, path))
            recordingPositions[path] = historyTarget.Position;
        else if (sessionResume is { } savedTarget && ReviewQueue.Paths.Equals(savedTarget.Path, path))
            recordingPositions[path] = savedTarget.Position;
        else if (loadedRecording && duration > 0)
            recordingPositions[path] = PlaybackMath.Clamp((long)Timeline.Value, duration);
    }
    private FileStream? recoveryLock;
    private string? recoveryPath;
    private long recoveryLastTick;
    private bool recoveryWarning;
    private string[] RecentPaths => (prefs.RecentSessions ?? Array.Empty<string>())
        .Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(ReviewQueue.Paths).Take(10).ToArray();

    private void RefreshSessionTitle()
    {
        Title = $"TrailCam Editor - {BuildInfo.EditorVersion} - {(sessionPath is null ? "Untitled session" : Path.GetFileName(sessionPath))}{(sessionDirty ? " *" : "")}";
    }
    private void MarkSessionDirty(bool changesReview = false)
    {
        if (loadingSession) return;
        if (changesReview) renderOptions = renderOptions with { Completed = false };
        if (recordings.Count == 0 && sessionPath is null && !sessionDirty) return;
        if (!sessionDirty) { sessionDirty = true; RefreshSessionTitle(); }
    }
    private void UpdateSessionControls()
    {
        bool ready = initialized && !queueBusy && !dragging;
        NewSessionMenu.IsEnabled = OpenSessionMenu.IsEnabled = ready;
        SaveSessionMenu.IsEnabled = SaveAsSessionMenu.IsEnabled = ready && recordings.Count > 0;
        RecentSessionMenu.IsEnabled = ready && RecentSessionMenu.HasItems;
    }
    private void ResetSessionState()
    {
        loadingSession = true;
        try
        {
            player?.Stop(); opening = loadedRecording = false; ResetTimeline();
            plans.Clear(); history.Clear(); recordingPositions.Clear(); historyResume = sessionResume = null;
            fileSizes.Clear(); calendarDates.Clear(); sourceFingerprints.Clear(); restoredPlanPaths.Clear();
            activeRecording = null; sessionPath = null; sessionFileFingerprint = null; sessionFormat = 0;
            renderOptions = new(); reviewMs = reviewTick = 0; sessionDirty = false;
            ApplyQueue(new QueueSnapshot(Array.Empty<string>(), QueueOrder.Name, null, Array.Empty<string>()));
        }
        finally { loadingSession = false; }
        RefreshSessionTitle();
    }
    private bool CaptureSourceFingerprints(IEnumerable<string> paths, out Dictionary<string, SourceFingerprint> captured)
    {
        captured = new(ReviewQueue.Paths);
        foreach (var path in paths)
        {
            if (SourceFingerprint.Read(path) is not { } fingerprint)
            { SessionError("Source unavailable: " + path); return false; }
            captured.Add(path, fingerprint);
        }
        return true;
    }
    private EditorSession CaptureSession()
    {
        var rows = CurrentPaths();
        if (rows.Length == 0 || CurrentIndex < 0) throw new InvalidOperationException("Select recordings first.");
        var entries = rows.Select(path =>
        {
            if (!sourceFingerprints.TryGetValue(path, out var fingerprint))
                throw new IOException("Source identity unavailable: " + path);
            return new SessionRecording(path, fingerprint,
                plans.TryGetValue(path, out var plan) ? plan : new EditPlan { BufferSeconds = DefaultBuffer });
        }).ToArray();
        long position = sessionResume is { } resume && ReviewQueue.Paths.Equals(resume.Path, rows[CurrentIndex])
            ? resume.Position : historyResume is { } h && ReviewQueue.Paths.Equals(h.Path, rows[CurrentIndex])
                ? h.Position : (long)Timeline.Value;
        return new EditorSession(Math.Max(1, sessionFormat), queueOrder, prefs.OutputFolder, CurrentIndex,
            PlaybackMath.Clamp(position, entries[CurrentIndex].Plan.Length), prefs.Muted, reviewMs, entries, renderOptions);
    }
    private string InitialSessionFolder()
    {
        if (sessionPath is not null && Directory.Exists(Path.GetDirectoryName(sessionPath))) return Path.GetDirectoryName(sessionPath)!;
        if (Directory.Exists(prefs.SessionFolder)) return prefs.SessionFolder;
        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }
    private void RememberSession(string path)
    {
        prefs = prefs with
        {
            SessionFolder = Path.GetDirectoryName(path) ?? "",
            RecentSessions = new[] { path }.Concat(RecentPaths).Distinct(ReviewQueue.Paths).Take(10).ToArray()
        };
        SaveSettings(); RefreshRecentSessionMenu(); UpdateSessionControls();
    }
    private void SessionError(string message)
    {
        Error(message);
        ThemedDialog.Show(this, message, "TrailCam Editor — Session", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);
    }
    private bool SaveSession(bool saveAs)
    {
        if (queueBusy || dragging || recordings.Count == 0) return false;
        try
        {
            string? destination = sessionPath;
            if (saveAs || destination is null)
            {
                var dialog = new SaveFileDialog
                {
                    Title = "Save editing session", Filter = "TrailCam Editor sessions (*.tce)|*.tce",
                    DefaultExt = ".tce", AddExtension = true, OverwritePrompt = true,
                    InitialDirectory = InitialSessionFolder(),
                    FileName = sessionPath is not null ? Path.GetFileName(sessionPath) : Path.GetFileNameWithoutExtension(recordings[0].Name) + ".tce"
                };
                if (dialog.ShowDialog(this) != true) return false;
                destination = dialog.FileName;
            }
            destination = Path.GetFullPath(destination);
            bool inPlace = sessionPath is not null && ReviewQueue.Paths.Equals(destination, sessionPath);
            var expected = inPlace ? sessionFileFingerprint : SourceFingerprint.Read(destination);
            var snapshot = CaptureSession();
            EditorSessionCodec.ValidateAbsolutePaths(snapshot);
            VerifySources(snapshot);
            int format = EditorSessionCodec.WriteFormat(snapshot.Order, inPlace ? sessionFormat : 2);
            // Preserve an older wire format backup on upgrade, or an explicitly
            // overwritten Save As destination. Unique backup names never replace one another.
            string? backup = expected is not null && (!inPlace || format > sessionFormat)
                ? EditorSessionFile.BackupPath(destination, inPlace ? sessionFormat : null) : null;
            byte[] bytes = EditorSessionCodec.Encode(snapshot, format);
            sessionFileFingerprint = EditorSessionFile.Write(destination, bytes, expected, backup);
            sessionPath = destination; sessionFormat = format; sessionDirty = false;
            ClearRecovery(); RememberSession(destination); RefreshSessionTitle();
            Status.Text = "Session saved: " + Path.GetFileName(destination) + (backup is null ? "" : " · Previous file backed up");
            return true;
        }
        catch (Exception ex) { SessionError("Could not save session: " + ex.Message); return false; }
    }
    private static void VerifySources(EditorSession snapshot)
    {
        foreach (var entry in snapshot.Recordings)
            if (!entry.Fingerprint.Matches(entry.Path))
                throw new IOException("Source missing or changed: " + entry.Path + "\nThe saved edit plan was not replaced.");
    }
    private EditorSession? VerifyOrRelink(EditorSession snapshot, out bool relocated)
    {
        relocated = false;
        EditorSessionCodec.ValidateAbsolutePaths(snapshot);
        var bad = snapshot.Recordings.Where(r => !r.Fingerprint.Matches(r.Path)).ToArray();
        if (bad.Length == 0) return snapshot;
        string examples = string.Join("\n", bad.Take(5).Select(r => r.Path));
        if (ThemedDialog.Show(this, $"{bad.Length:N0} source(s) are missing or modified.\n\n{examples}\n\nLocate a folder containing the matching originals? The saved file size and last-write time must match.",
            "Source verification", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return null;
        var folder = new OpenFolderDialog { Title = "Locate matching original recordings" };
        if (folder.ShowDialog(this) != true) return null;
        var entries = snapshot.Recordings.Select(r =>
        {
            if (r.Fingerprint.Matches(r.Path)) return r;
            string candidate = Path.Combine(folder.FolderName, Path.GetFileName(r.Path));
            if (!r.Fingerprint.Matches(candidate)) throw new IOException("Matching original not found: " + candidate);
            return r with { Path = candidate };
        }).ToArray();
        var result = snapshot with { Recordings = entries };
        EditorSessionCodec.ValidateAbsolutePaths(result);
        VerifySources(result);
        relocated = true;
        return result;
    }
    private bool OpenSession(string path, bool recovered = false)
    {
        if (queueBusy || dragging) return false;
        try
        {
            path = Path.GetFullPath(path);
            if (!string.Equals(Path.GetExtension(path), ".tce", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Select a .tce session file.");
            var read = EditorSessionFile.Read(path);
            var snapshot = VerifyOrRelink(read.Session, out bool relocated);
            if (snapshot is null) return false;
            if (!recovered && !ConfirmDiscardDraft()) return false;
            // A save in the preceding dialog may have changed the file being opened.
            if (!read.Fingerprint.Matches(path)) throw new IOException("Session file changed during open. Open it again.");
            VerifySources(snapshot);
            if (!recovered) ClearRecovery();
            ResetSessionState();
            loadingSession = true;
            try
            {
                sessionPath = recovered ? null : path; sessionFileFingerprint = recovered ? null : read.Fingerprint;
                sessionFormat = recovered ? 0 : snapshot.Format; renderOptions = snapshot.Render;
                reviewMs = snapshot.ReviewMs; reviewTick = 0;
                var active = snapshot.Recordings[snapshot.Selected];
                prefs = prefs with { OutputFolder = snapshot.Destination, Muted = snapshot.Muted,
                    SourceFolder = Path.GetDirectoryName(active.Path) ?? "", BufferSeconds = active.Plan.BufferSeconds };
                foreach (var row in snapshot.Recordings)
                {
                    plans[row.Path] = row.Plan; sourceFingerprints[row.Path] = row.Fingerprint;
                    restoredPlanPaths.Add(row.Path); fileSizes[row.Path] = row.Fingerprint.Bytes;
                }
                ReloadSourceHistory();
                sessionResume = (active.Path, snapshot.Playhead);
                ApplyQueue(new QueueSnapshot(snapshot.Recordings.Select(r => r.Path).ToArray(), snapshot.Order, active.Path, new[] { active.Path }));
                sessionDirty = recovered || relocated;
            }
            finally { loadingSession = false; }
            if (!recovered) RememberSession(path);
            RefreshLabels(); RefreshSessionTitle(); RefreshControls();
            Status.Text = recovered ? "Recovered unsaved session · Save As to keep it."
                : $"Session opened · {snapshot.Recordings.Length:N0} sources verified" + (relocated ? " · Save to keep relinked paths" : "")+(sourceHistory.Skipped>0?" · Some history records unreadable":"");
            return true;
        }
        catch (Exception ex) { SessionError("Could not open session: " + ex.Message); return false; }
    }
    private void NewSessionClick(object sender, RoutedEventArgs e)
    {
        if (queueBusy || dragging || !ConfirmDiscardDraft()) return;
        ClearRecovery(); ResetSessionState();
        Status.Text = "New session · Select recordings or open a saved session.";
    }
    private void OpenSessionClick(object sender, RoutedEventArgs e)
    {
        if (queueBusy || dragging) return;
        var dialog = new OpenFileDialog { Title = "Open editing session", Filter = "TrailCam Editor sessions (*.tce)|*.tce",
            InitialDirectory = InitialSessionFolder(), CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) OpenSession(dialog.FileName);
    }
    private void SaveSessionClick(object sender, RoutedEventArgs e) => SaveSession(false);
    private void SaveAsSessionClick(object sender, RoutedEventArgs e) => SaveSession(true);
    private void RefreshRecentSessionMenu()
    {
        RecentSessionMenu.Items.Clear();
        int index = 0;
        foreach (string path in RecentPaths)
        {
            var header = new TextBlock
            {
                Text = $"{++index}. {path}"
            };
            var item = new MenuItem { Header = header };
            item.Click += (_, _) =>
            {
                if (!queueBusy && !dragging) OpenSession(path);
            };
            RecentSessionMenu.Items.Add(item);
        }
    }

    // Local dialogs avoid changing TCO's shared two-choice dialog.
    private Window SessionDialog(string title, double width)
    {
        var w = new Window { Owner = this, Title = title, Width = width, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        w.SetResourceReference(StyleProperty, typeof(Window));
        w.SetResourceReference(BackgroundProperty, "WindowBrush");
        w.SetResourceReference(ForegroundProperty, "TextBrush");
        return w;
    }
    private int SessionChoice(string title, string message, string first, string second, bool enableFirst = true)
    {
        var w = SessionDialog(title, 550);
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,20) });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        int choice = 0;
        void Add(string label, int result, bool enabled = true)
        {
            var b = new Button { Content = label, MinWidth = 86, Margin = new Thickness(8,0,0,0),
                IsEnabled = enabled, IsCancel = result == 0, IsDefault = result == 0 };
            b.Click += (_, _) => { choice = result; w.Close(); };
            actions.Children.Add(b);
        }
        Add(first, 1, enableFirst); Add(second, 2); Add("Cancel", 0);
        panel.Children.Add(actions); w.Content = panel; w.ShowDialog();
        return choice;
    }
    private bool ConfirmDiscardDraft()
    {
        if (!sessionDirty) return true;
        int choice = SessionChoice("Unsaved session", recordings.Count == 0
            ? "The queue is empty. Discard changes to the current session? The previously saved file is unchanged."
            : "Save changes to this editing session before continuing?", "Save", "Discard", recordings.Count > 0);
        return choice == 2 || choice == 1 && SaveSession(false);
    }

    // A lock protects the single crash-recovery slot from simultaneous TCE instances.
    private void InitializeRecovery()
    {
        try
        {
            string dir = Path.Combine(Path.GetDirectoryName(store.PathName)!, "Recovery");
            Directory.CreateDirectory(dir);
            recoveryLock = new FileStream(Path.Combine(dir, "Recovery.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            recoveryPath = Path.Combine(dir, "Unsaved.tce");
            if (File.Exists(recoveryPath))
            {
                int choice = SessionChoice("Recover unsaved session?", "An unsaved recovery snapshot remains from a previous run. Recover it, discard it, or cancel to leave it untouched.", "Recover", "Discard");
                if (choice == 1) { if (!OpenSession(recoveryPath, true)) DisableRecovery(); }
                else if (choice == 2) ClearRecovery();
                else DisableRecovery();
            }
        }
        catch (Exception ex) { DisableRecovery(); Error("Automatic recovery unavailable; save manually. " + ex.Message); }
    }
    private void DisableRecovery()
    {
        recoveryPath = null; recoveryLock?.Dispose(); recoveryLock = null;
    }
    private void ClearRecovery()
    {
        if (recoveryPath is null) return;
        try { File.Delete(recoveryPath); }
        catch (Exception ex) { DisableRecovery(); Error("Recovery snapshot could not be removed: " + ex.Message); }
    }
    private void RecoveryTick()
    {
        long now = Environment.TickCount64;
        if (recoveryPath is null || !sessionDirty || loadingSession || queueBusy || dragging || recordings.Count == 0 ||
            now - recoveryLastTick < 10_000) return;
        recoveryLastTick = now;
        try
        {
            var snapshot = CaptureSession();
            // Preserve edits even if the source becomes unavailable; verify on recovery open.
            byte[] bytes = EditorSessionCodec.Encode(snapshot);
            EditorSessionFile.Write(recoveryPath, bytes, SourceFingerprint.Read(recoveryPath));
            recoveryWarning = false;
        }
        catch (Exception ex)
        {
            if (!recoveryWarning) Error("Recovery snapshot failed; save manually. " + ex.Message);
            recoveryWarning = true;
        }
    }
}
