using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TrailCam.Shared;
using TrailCam.Shared.Editor;
using TrailCam.UI;

namespace TrailCamEditor;

public partial class MainWindow : Window
{
    private readonly SettingsStore store;
    private AppSettings settings;
    private EditorPreferences prefs;
    private readonly DispatcherTimer timer;
    private VlcPlayer? player;
    private IReadOnlyList<Recording> recordings = Array.Empty<Recording>();
    private bool initialized, opening, pauseAfterLoad, updatingTimeline, dragging, loadedRecording;
    private DateTime openingSince;
    private enum ScrubPhase { Idle, Live, Pausing, Final, Held }
    private ScrubPhase scrub;
    private bool pendingSeek, restorePlaying, clipSeekable, centerQueued, restartingScrub;
    private long scrubTarget, phaseAt, lastSeekAt;
    private const int SeekInterval = 50, LiveSettle = 100, PauseTimeout = 600, FinalSettle = 350;
    private const string ReadyMessage = "Ready · Space play/pause · Left/Right seek 1s · Ctrl+Left/Right previous/next · Enter accept · X exclude";
    private long duration;
    // Native next-frame is asynchronous. Wait for pause, then pace requests
    // separately from live scrub seeking; never seek backwards to settle a step.
    private readonly FrameStepClock frameClock = new();
    private int pendingForwardFrames;
    private long frameRequestedAt, frameSettleUntil;
    private DecodedFramePreview? decodedSession;
    private DecodedFrame? decodedFrame;
    private CancellationTokenSource? decoding;
    private readonly System.Collections.Generic.Queue<int> decodedSteps = new();
    private long decodeRequestedAt;
    private bool previewHandoff;
    private bool FrameBusy => restoringSessionPosition || pendingForwardFrames > 0 || decodedSteps.Count > 0 || decoding is not null ||
        previewHandoff || Environment.TickCount64 < frameSettleUntil;
    private const int FrameSettleMs = 100, MaxPendingFrames = 8;
    private readonly Dictionary<string, EditPlan> plans = new(StringComparer.OrdinalIgnoreCase);
    private readonly EditHistory history = new();
    private bool updatingPlanControls;
    private EditPlan? displayedPlan;
    private long displayedDuration = -1;
    private bool displayedLoaded;
    private (string Path, long Position)? historyResume;
    private EditPlan? CurrentPlan => activeRecording is Recording recording && plans.TryGetValue(recording.FullPath, out var plan) ? plan : null;
    private int DefaultBuffer => Math.Clamp(prefs.BufferSeconds, 0, 5);
    private bool CanEdit => initialized && !queueBusy && !opening && !FrameBusy && loadedRecording && clipSeekable &&
        duration > 0 && CurrentPlan is { } plan && plan.Length == duration;
    private WindowState lastState = WindowState.Normal;

    public MainWindow(SettingsStore store, SettingsLoad loaded)
    {
        this.store = store; settings = loaded.Settings;
        prefs = settings.Editor ?? new();
        var found = DependencyLocator.Discover(AppKind.Editor, AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        string Find(string name) => found.FirstOrDefault(d => d.Name == name)?.Location ?? "";
        prefs = prefs with {
            VlcFolder = string.IsNullOrWhiteSpace(prefs.VlcFolder) ? Find("LibVLC") : prefs.VlcFolder,
            FFmpeg = string.IsNullOrWhiteSpace(prefs.FFmpeg) ? Find("FFmpeg") : prefs.FFmpeg,
            FFprobe = string.IsNullOrWhiteSpace(prefs.FFprobe) ? DependencyLocator.ProbeFor(string.IsNullOrWhiteSpace(prefs.FFmpeg)?Find("FFmpeg"):prefs.FFmpeg,Find("FFprobe")) : prefs.FFprobe
        };
        InitializeComponent();
        RefreshRecentSessionMenu();
        WindowPersistence.Restore(this, settings.Window);
        lastState = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        StateChanged += (_, _) => { if (WindowState != WindowState.Minimized) lastState = WindowState; };
        QueueColumn.Width = new GridLength(double.IsFinite(prefs.QueueWidth) ? Math.Clamp(prefs.QueueWidth, 220, 600) : 320);
        Timeline.PreviewMouseLeftButtonDown += TimelineMouseDown;
        Timeline.PreviewMouseMove += TimelineMouseMove;
        Timeline.PreviewMouseLeftButtonUp += TimelineMouseUp;
        Timeline.LostMouseCapture += (_, _) => FinishDrag();
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) => Poll();
        Loaded += (_, _) =>
        {
            initialized = true;
            RefreshLabels(); InitializeVlc(); RefreshControls();
            if (loaded.Warning is not null) Status.Text = loaded.Warning;
            RefreshSessionTitle(); InitializeRecovery();
            timer.Start();
        };
        Closing += (_, e) =>
        {
            if (queueBusy) { e.Cancel = true; return; }
            if (!ConfirmDiscardDraft()) { e.Cancel = true; return; }
            timer.Stop(); ClearRecovery(); DisableRecovery();
            ReleaseVlc();
            prefs = prefs with { QueueWidth = QueueColumn.ActualWidth };
            settings = settings with { Window = WindowPersistence.Capture(this, lastState) ?? settings.Window, Editor = prefs };
            SaveSettings();
        };
        SyncOrderBox(); RefreshLabels(); RefreshPlanUI(); RefreshControls(); RefreshSessionTitle();
    }

    private void RefreshLabels()
    {
        DarkModeMenu.IsChecked = settings.DarkMode;
        ThemeButton.Content = settings.DarkMode ? "Light mode" : "Dark mode";
        OutputLabel.Text = string.IsNullOrWhiteSpace(prefs.OutputFolder) ? "No output folder selected" : prefs.OutputFolder;
        OutputLabel.ToolTip = OutputLabel.Text;
        MuteButton.Content = prefs.Muted ? "Unmute (M)" : "Mute (M)";
        QueueSummary.Text = recordings.Count == 0 ? "No recordings selected" : $"{recordings.Count:N0} recordings selected";
        QueueHeader.Text = $"Recording queue · {batch.Reviewed:N0}/{recordings.Count:N0} reviewed"+(recordings.Any(r=>r.Historical)?$" · {recordings.Count(r=>r.Historical):N0} [H]":"");
        DependencySummary.Text = player is null ? "VLC not ready" : "VLC " + player.Version.Split(' ')[0] + " ready";
    }
    private void SaveSettings()
    {
        try { store.Save(settings with { Editor = prefs }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Error("Unable to save settings: " + ex.Message); }
    }
    private void Error(string message)
    {
        Status.Text = message;
        Status.ToolTip = message;
    }
    private void InitializeVlc()
    {
        ReleaseVlc();
        try
        {
            if (string.IsNullOrWhiteSpace(prefs.VlcFolder)) throw new InvalidOperationException("Select your 64-bit VLC 3.x folder in Settings.");
            player = new VlcPlayer(prefs.VlcFolder, Video.VideoHandle);
            player.Mute(prefs.Muted);
            Status.Text = "VLC ready — select recordings.";
            if (activeRecording is Recording) LoadCurrent();
        }
        catch (Exception ex) { Error("VLC: " + ex.Message); }
        RefreshLabels(); RefreshControls();
    }
    private void ReleaseVlc()
    {
        CancelNativeFrames();
        CancelScrub(); clipSeekable = false;
        opening = false; loadedRecording = false;
        player?.Dispose(); player = null;
    }
    private void SelectRecordings(object sender, RoutedEventArgs e)
    {
        if (queueBusy || dragging) return;
        var paths = PickRecordings("Select trail camera recordings");
        if (paths is null || paths.Length == 0) return;
        if (paths.Length > ReviewQueue.Maximum) { Error("Select at most 20,000 recordings."); return; }
        if (!CaptureSourceFingerprints(paths, out var captured)) return;
        ReloadSourceHistory();
        if (!ConfirmHistoricalSelection(captured) || !ConfirmDiscardDraft()) return;
        ClearRecovery(); ResetSessionState();
        foreach (var (path, fingerprint) in captured) sourceFingerprints[path] = fingerprint;
        prefs = prefs with { SourceFolder = Path.GetDirectoryName(paths[0]) ?? "" };
        ApplyQueue(new QueueSnapshot(paths, QueueOrder.Name, paths[0], new[] { paths[0] }));
        MarkSessionDirty(true);
        SaveSettings();
    }
    private void QueueSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || updatingQueue) return;
        // Bulk selection retains the current preview where possible. A newly
        // selected single row becomes the active recording.
        var chosen = Queue.SelectedItems.Count == 1 ? Queue.SelectedItems[0] as Recording :
            activeRecording is not null && Queue.SelectedItems.Contains(activeRecording) ? activeRecording :
            e.AddedItems.OfType<Recording>().LastOrDefault() ?? Queue.SelectedItems.OfType<Recording>().FirstOrDefault();
        ActivateRecording(chosen);
        RefreshControls();
    }
    private void ActivateRecording(Recording? item)
    {
        bool same = activeRecording is not null && item is not null &&
            ReviewQueue.Paths.Equals(activeRecording.FullPath, item.FullPath);
        if (!same && activeRecording is { } previous && !loadingSession)
            RememberRecordingPosition(previous.FullPath);
        activeRecording = item;
        CurrentLabel.Text = item is null ? "No recording selected" : $"{item.Number} / {recordings.Count}    {item.Name}";
        CurrentLabel.ToolTip = item?.FullPath;
        if (historyResume is { } resume && (item is null || !ReviewQueue.Paths.Equals(resume.Path, item.FullPath))) historyResume = null;
        if (!same)
        {
            if (sessionResume is { } pending && (item is null || !ReviewQueue.Paths.Equals(pending.Path, item.FullPath))) sessionResume = null;
            MarkSessionDirty();
            if (item is not null)
            {
                // Opening a saved session and undo/redo have explicit targets
                // which take precedence over ordinary per-recording memory.
                if (sessionResume is null && historyResume is null &&
                    recordingPositions.TryGetValue(item.FullPath, out long remembered))
                    sessionResume = (item.FullPath, remembered);
                ScheduleCenterQueue(); LoadCurrent();
            }
            else { player?.Stop(); opening = loadedRecording = false; ResetTimeline(); }
        }
        RefreshPlanUI(); RefreshControls();
    }
    private void LoadCurrent(bool autoplay = false)
    {
        ResetTimeline(); loadedRecording = false; opening = false;
        if (activeRecording is not Recording item) return;
        if (!sourceFingerprints.TryGetValue(item.FullPath, out var fingerprint) || !fingerprint.Matches(item.FullPath))
        { player?.Stop(); Error("Source changed or unavailable. Original session edits preserved: " + item.FullPath); RefreshControls(); return; }
        if (player is null) { Error("Set the VLC folder in Settings to play recordings."); RefreshControls(); return; }
        try
        {
            pauseAfterLoad = !autoplay;
            player.Mute(pauseAfterLoad || prefs.Muted);
            player.Load(item.FullPath);
            openingSince = DateTime.UtcNow; opening = true;
            Status.Text = "Loading " + item.Name + "…";
        }
        catch (Exception ex) { Error(ex.Message); player.Stop(); }
        RefreshControls();
    }
    private void Poll()
    {
        TickReviewTime(); RecoveryTick();
        if (player is null || activeRecording is not Recording) return;
        try
        {
            var state = player.State;
            if (opening)
            {
                if (state == VlcState.Error || DateTime.UtcNow - openingSince > TimeSpan.FromSeconds(15))
                {
                    opening = false; player.Stop(); Error("VLC could not open the recording. Select it again or press Play to retry.");
                }
                else if (state == VlcState.Playing && player.VideoReady && player.Duration > 0)
                {
                    if (pauseAfterLoad) { player.Pause(true); if (player.Seekable) player.Seek(0); }
                    player.Mute(prefs.Muted);
                    opening = false; loadedRecording = true; clipSeekable = player.Seekable;
                    Status.Text = ReadyMessage;
                }
            }
            else if (loadedRecording && state == VlcState.Error)
            { CancelNativeFrames(); CancelScrub(); loadedRecording = false; ApplyMute(); RefreshPlanUI(); Error("Playback error. Press Play to retry."); }
            if (loadedRecording)
            {
                duration = Math.Max(duration, player.Duration);
                // Session lengths may come from v1.x FFprobe video limits rather
                // than VLC container duration. Keep verified saved lengths when
                // the clocks differ by at most half a second; never rewrite marks.
                if (activeRecording is { } rec && restoredPlanPaths.Contains(rec.FullPath) &&
                    CurrentPlan is { Length: > 0 } restored && player.Duration >= restored.Length && player.Duration - restored.Length <= 500)
                    duration = restored.Length;
                clipSeekable |= player.Seekable;
                EnsureCurrentPlan();
                if (scrub != ScrubPhase.Idle) TickScrub(state);
                if (scrub == ScrubPhase.Idle && !dragging) TickFrameSteps(player.State);
                if (scrub == ScrubPhase.Idle && !dragging)
                {
                    updatingTimeline = true;
                    Timeline.Maximum = Math.Max(1, duration);
                    if (player.State is VlcState.Ended or VlcState.Stopped)
                        CancelNativeFrames();
                    Timeline.Value = player.State == VlcState.Ended ? duration : DisplayedFramePosition(player.Position);
                    updatingTimeline = false;
                }
                UpdateClock((long)Timeline.Value);
                if (sessionResume is { } saved && clipSeekable && duration > 0 &&
                    activeRecording is Recording sessionItem && ReviewQueue.Paths.Equals(saved.Path, sessionItem.FullPath))
                {
                    sessionResume = null;
                    if (saved.Position > 0)
                    {
                        RequestSeek(saved.Position, true, false);
                        restoringSessionPosition = scrub != ScrubPhase.Idle;
                    }
                }
                if (historyResume is { } resume && clipSeekable && duration > 0 &&
                    activeRecording is Recording item && string.Equals(resume.Path, item.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    historyResume = null;
                    RequestSeek(resume.Position, true);
                }
            }
            RefreshControls();
        }
        catch (Exception ex) { CancelNativeFrames(); CancelScrub(); opening = loadedRecording = false; ApplyMute(); RefreshPlanUI(); Error(ex.Message); RefreshControls(); }
    }
    private void RefreshControls()
    {
        PreviousButton.IsEnabled = !queueBusy && CurrentIndex > 0;
        NextButton.IsEnabled = !queueBusy && CurrentIndex >= 0 && CurrentIndex < recordings.Count - 1;
        PlayButton.IsEnabled = !queueBusy && player is not null && CurrentIndex >= 0 && !opening;
        bool canSeek = !queueBusy && loadedRecording && player is not null && clipSeekable && duration > 0;
        Timeline.IsEnabled = BackFrame.IsEnabled = ForwardFrame.IsEnabled = BackSecond.IsEnabled = ForwardSecond.IsEnabled = canSeek;
        MuteButton.IsEnabled = !queueBusy && player is not null;
        PlayButton.Content = loadedRecording && (scrub != ScrubPhase.Idle ? restorePlaying : player?.State == VlcState.Playing) ? "Pause" : "Play";
        UpdateEditAvailability();
        UpdateQueueControls(); UpdateSessionControls();
    }
    private void ResetTimeline()
    {
        CancelNativeFrames();
        CancelScrub(); clipSeekable = false;
        duration = 0; updatingTimeline = true; Timeline.Value = 0; Timeline.Maximum = 1; updatingTimeline = false; UpdateClock(0);
        PlanTimeline.Plan = null; displayedLoaded = false;
    }
    private static string Format(long milliseconds)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return $"{(long)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds:000}";
    }
    private void UpdateClock(long position)
    {
        Clock.Text = $"{Format(position)} / {Format(duration)}";
        Clock.ToolTip = decodedFrame is not null
            ? "Timestamp of the FFmpeg-decoded frame. Initial anchor uses the VLC displayed clock."
            : frameClock.IsActive
                ? "Estimated frame position from native VLC stepping and nominal frame rate. Seek or play to resynchronize."
                : "Elapsed / total recording time";
    }
    // Schedule after WPF has processed selection/layout (including keyboard BringIntoView).
    // Never force scroll on a timer: manual scrolling is preserved until selection changes.
    private void ScheduleCenterQueue()
    {
        if (centerQueued) return;
        centerQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            centerQueued = false;
            if (CurrentIndex < 0) return;
            Queue.ApplyTemplate();
            var scroll = FindScrollViewer(Queue);
            if (scroll is null || scroll.ViewportHeight < 1) { Queue.ScrollIntoView(activeRecording); return; }
            int visible = (int)Math.Floor(scroll.ViewportHeight);
            scroll.ScrollToVerticalOffset(QueueMath.CenteredTop(CurrentIndex, recordings.Count, visible));
        }));
    }
    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer) return viewer;
            if (FindScrollViewer(child) is { } nested) return nested;
        }
        return null;
    }
    private void TimelineMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Timeline.IsEnabled || !clipSeekable) return;
        if (Timeline.Template.FindName("PART_Track", Timeline) is not Track track) return;
        if (!Timeline.CaptureMouse()) return;
        Timeline.Focus();
        dragging = true;
        RequestSeek(PointerTarget(track, e.GetPosition(track).X));
        e.Handled = true;
    }
    private void TimelineMouseMove(object sender, MouseEventArgs e)
    {
        if (!dragging) return;
        if (e.LeftButton != MouseButtonState.Pressed) { FinishDrag(); return; }
        if (Timeline.Template.FindName("PART_Track", Timeline) is Track track)
            RequestSeek(PointerTarget(track, e.GetPosition(track).X));
        e.Handled = true;
    }
    private void TimelineMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!dragging) return;
        if (Timeline.Template.FindName("PART_Track", Timeline) is Track track)
            RequestSeek(PointerTarget(track, e.GetPosition(track).X));
        FinishDrag();
        e.Handled = true;
    }
    private long PointerTarget(Track track, double x)
    {
        // Use the track geometry rather than its previous layout's thumb offset.
        double thumbWidth = track.Thumb?.ActualWidth ?? 0;
        double travel = track.ActualWidth - thumbWidth;
        if (travel <= 0 || !double.IsFinite(x)) return (long)Timeline.Value;
        double fraction = Math.Clamp((x - thumbWidth / 2) / travel, 0, 1);
        if (track.IsDirectionReversed) fraction = 1 - fraction;
        return (long)Math.Round(fraction * duration);
    }
    private void FinishDrag()
    {
        if (!dragging) return;
        dragging = false;
        // A settled held frame needs no second seek. Resume only if the
        // recording was playing before the drag; otherwise leave it paused.
        if (scrub == ScrubPhase.Held)
        {
            if (restorePlaying) player?.Pause(false);
            FinishScrub();
        }
        else if (scrub == ScrubPhase.Live) pendingSeek = true;
        if (Timeline.IsMouseCaptured) Timeline.ReleaseMouseCapture();
    }
    private void TimelineChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!initialized || updatingTimeline || !loadedRecording) return;
        RequestSeek((long)e.NewValue);
    }
    private void SetDisplayedPosition(long target)
    {
        updatingTimeline = true;
        Timeline.Value = target;
        updatingTimeline = false;
        UpdateClock(target);
    }
    private void ApplyMute() => player?.Mute(prefs.Muted || (opening && pauseAfterLoad) || scrub != ScrubPhase.Idle);

    // Play silently only while servicing a live target. A stationary drag
    // settles to a paused frame without dropping mouse capture; motion resumes
    // seeking, and release restores the pre-drag playback state.
    private void RequestSeek(long target, bool forcePause = false, bool markSession = true)
    {
        if (player is null || !loadedRecording || !clipSeekable || duration <= 0) return;
        target = ScrubMath.FinalTarget(target, duration);
        // Repeated mouse events at the same time must not wake a settled
        // drag or restart a pause/final-seek already in progress.
        if (dragging && !forcePause && scrub != ScrubPhase.Idle && target == scrubTarget) return;
        CancelNativeFrames();
        if (markSession) MarkSessionDirty();
        bool starting = scrub == ScrubPhase.Idle;
        if (starting)
        {
            restorePlaying = player.State == VlcState.Playing;
            lastSeekAt = 0;
        }
        if (forcePause) restorePlaying = false;
        if (scrub != ScrubPhase.Live)
        {
            scrub = ScrubPhase.Live;
            phaseAt = Environment.TickCount64;
            pendingSeek = true;
        }
        if (scrubTarget != target) pendingSeek = true;
        scrubTarget = target;
        SetDisplayedPosition(target);
        if (starting) ApplyMute();
        // The timer alone drains the newest target; mouse movement never queues native seeks.
    }
    private void TickScrub(VlcState state)
    {
        if (player is null || scrub == ScrubPhase.Idle) return;
        long now = Environment.TickCount64;
        if (state == VlcState.Error)
        {
            FinishScrub("VLC reported a seek error. Select the recording again.");
            return;
        }
        switch (scrub)
        {
            case ScrubPhase.Live:
                if (state is VlcState.Stopped or VlcState.Ended)
                {
                    if (restartingScrub)
                    {
                        if (now - phaseAt >= PauseTimeout * 3)
                            FinishScrub("VLC could not reopen the recording for scrubbing.");
                        return;
                    }
                    // Reopen from EOF without discarding the user's latest seek target.
                    if (activeRecording is not Recording item) { FinishScrub(); return; }
                    restartingScrub = true;
                    player.Load(item.FullPath);
                    ApplyMute();
                    pendingSeek = true; phaseAt = now;
                    return;
                }
                if (state != VlcState.Playing)
                {
                    if (now - phaseAt >= PauseTimeout * 3)
                    {
                        player.Pause(true);
                        FinishScrub("VLC did not resume for scrubbing. Try Play or select the recording again.");
                    }
                    else if (state == VlcState.Paused) player.Pause(false);
                    return;
                }
                restartingScrub = false;
                if (pendingSeek && now - lastSeekAt >= SeekInterval)
                {
                    player.Seek(ScrubMath.LiveTarget(scrubTarget, duration));
                    pendingSeek = false; lastSeekAt = phaseAt = now;
                }
                if (!pendingSeek && now - lastSeekAt >= LiveSettle)
                {
                    if (restorePlaying && !dragging)
                    {
                        player.Seek(scrubTarget);
                        FinishScrub();
                    }
                    else
                    {
                        player.Pause(true);
                        scrub = ScrubPhase.Pausing; phaseAt = now;
                    }
                }
                break;
            case ScrubPhase.Pausing:
                if (state == VlcState.Paused)
                {
                    player.Seek(scrubTarget);
                    scrub = ScrubPhase.Final; phaseAt = now;
                }
                else if (state is VlcState.Ended or VlcState.Stopped)
                { scrub = ScrubPhase.Live; pendingSeek = true; phaseAt = now; }
                else if (now - phaseAt >= PauseTimeout)
                {
                    player.Pause(true);
                    FinishScrub("Seek settling timed out; check the displayed frame.");
                }
                break;
            case ScrubPhase.Final:
                if (now - phaseAt >= FinalSettle)
                {
                    bool confirmed = Math.Abs(player.Position - scrubTarget) <= 250;
                    if (dragging && state == VlcState.Paused)
                    {
                        // Keep the pointer captured and the timeline at its target.
                        // Do not call FinishScrub here, which releases the drag.
                        scrub = ScrubPhase.Held;
                        if (!confirmed) Status.Text = "Seek position not confirmed by VLC; check the displayed frame.";
                    }
                    else
                    {
                        if (restorePlaying && state == VlcState.Paused) player.Pause(false);
                        FinishScrub(confirmed ? null : "Seek position not confirmed by VLC; check the displayed frame.");
                    }
                }
                break;
            case ScrubPhase.Held:
                // RequestSeek re-enters Live if the pointer actually moves.
                // A stationary pointer never leaves the preview playing.
                break;
        }
    }
    private void CancelScrub()
    {
        dragging = false; scrub = ScrubPhase.Idle; restoringSessionPosition = false;
        pendingSeek = restorePlaying = restartingScrub = false; phaseAt = lastSeekAt = 0;
        if (Timeline.IsMouseCaptured) Timeline.ReleaseMouseCapture();
        if (previewHandoff) { previewHandoff = false; HideDecodedPreview(); }
    }
    private void FinishScrub(string? warning = null)
    {
        CancelScrub(); ApplyMute();
        if (warning is null) Status.Text = ReadyMessage;
        else Error(warning);
    }
    private void Step(long offset, bool pause)
    {
        if (queueBusy || player is null || !loadedRecording || !clipSeekable) return;
        long position = scrub == ScrubPhase.Idle ?
            (player.State == VlcState.Ended ? duration : DisplayedFramePosition(player.Position)) : scrubTarget;
        RequestSeek(position + offset, pause);
    }
    private void TogglePlay()
    {
        if (queueBusy || player is null || CurrentIndex < 0 || opening) return;
        MarkSessionDirty();
        // Resume VLC at the decoded frame rather than the stale native clock.
        if (decodedFrame is { } still)
        {
            RequestSeek(still.Position);
            if (scrub != ScrubPhase.Idle)
            {
                restorePlaying = true;
                previewHandoff = true;
                ShowDecodedPreview(still.Image);
                Status.Text = "Resuming VLC from decoded frame…";
            }
            RefreshControls();
            return;
        }
        bool hadFrameEstimate = frameClock.IsActive;
        CancelNativeFrames();
        if (hadFrameEstimate) Status.Text = ReadyMessage;
        try
        {
            if (scrub != ScrubPhase.Idle)
            {
                restorePlaying = !restorePlaying;
                if (scrub == ScrubPhase.Pausing || scrub == ScrubPhase.Final)
                {
                    scrub = ScrubPhase.Live; pendingSeek = true; phaseAt = Environment.TickCount64;
                }
            }
            else if (!loadedRecording || player.State is VlcState.Ended or VlcState.Stopped or VlcState.Error) LoadCurrent(true);
            else if (player.State == VlcState.Playing) player.Pause(true);
            else player.Pause(false);
        }
        catch (Exception ex) { Error(ex.Message); }
        RefreshControls();
    }
    private void Navigate(int offset)
    {
        int index = CurrentIndex + offset;
        if (!queueBusy && index >= 0 && index < recordings.Count) SelectCurrent(index);
    }
    private void ToggleMute()
    {
        prefs = prefs with { Muted = !prefs.Muted }; MarkSessionDirty();
        ApplyMute(); RefreshLabels(); SaveSettings();
    }
    private void PreviousClick(object s, RoutedEventArgs e) => Navigate(-1);
    private void NextClick(object s, RoutedEventArgs e) => Navigate(1);
    private void PlayClick(object s, RoutedEventArgs e) => TogglePlay();
    private void BackSecondClick(object s, RoutedEventArgs e) => Step(-1000, false);
    private void ForwardSecondClick(object s, RoutedEventArgs e) => Step(1000, false);
    private void BackFrameClick(object s, RoutedEventArgs e) => RequestBackwardFrame();
    private void ForwardFrameClick(object s, RoutedEventArgs e) => RequestForwardFrame();
    private void ShowDecodedPreview(System.Windows.Media.Imaging.BitmapSource image)
    {
        // HwndHost owns a separate native window; hiding it is necessary
        // for WPF to display the still, not merely layering an Image on top.
        Video.Visibility = Visibility.Hidden;
        DecodedPreview.Source = image;
        DecodedPreview.Visibility = Visibility.Visible;
    }
    private void HideDecodedPreview()
    {
        DecodedPreview.Visibility = Visibility.Collapsed;
        DecodedPreview.Source = null;
        Video.Visibility = Visibility.Visible;
    }
    private void CancelNativeFrames()
    {
        pendingForwardFrames = 0;
        frameRequestedAt = frameSettleUntil = 0;
        frameClock.Reset();
        decodedSteps.Clear();
        var old = decoding;
        decoding = null;
        old?.Cancel(); // the async operation owns disposal and temporary-file cleanup
        decodedSession = null;
        decodedFrame = null;
        decodeRequestedAt = 0;
        previewHandoff = false;
        HideDecodedPreview();
    }
    private long DisplayedFramePosition(long reported) => decodedFrame is { } still
        ? PlaybackMath.Clamp(still.Position, duration) : frameClock.Observe(reported, duration);

    private void RequestBackwardFrame() => RequestDecodedStep(-1);
    private void RequestDecodedStep(int direction)
    {
        if (queueBusy || player is null || !loadedRecording || !clipSeekable || dragging || previewHandoff) return;
        if (player.State is VlcState.Ended or VlcState.Stopped or VlcState.Error)
        { Error("Scrub back from the end before using frame preview."); return; }
        if (!File.Exists(prefs.FFmpeg) || !File.Exists(prefs.FFprobe))
        { Error("Previous frame requires FFmpeg and FFprobe. Set their locations in Settings."); return; }
        pendingForwardFrames = 0;
        if (decodedSteps.Count == 0) decodeRequestedAt = Environment.TickCount64;
        if (decodedSteps.Count < MaxPendingFrames) decodedSteps.Enqueue(direction);
        if (scrub != ScrubPhase.Idle) restorePlaying = false;
        try
        {
            if (scrub == ScrubPhase.Idle) TickFrameSteps(player.State);
            RefreshControls();
        }
        catch (Exception ex) { decodedSteps.Clear(); Error("Frame preview: " + ex.Message); RefreshControls(); }
    }

    private void TickFrameSteps(VlcState state)
    {
        if (previewHandoff || decoding is not null) return;
        if (decodedSteps.Count > 0)
        {
            if (player is null || activeRecording is not Recording item) return;
            long now = Environment.TickCount64;
            if (state is VlcState.Ended or VlcState.Stopped or VlcState.Error ||
                now - decodeRequestedAt > 2500)
            { decodedSteps.Clear(); Error("VLC could not pause for frame preview. Try again."); return; }
            if (now < frameSettleUntil) return;
            if (state == VlcState.Playing) { player.Pause(true); return; }
            if (state != VlcState.Paused) return;
            // Use the visible estimate, not VLC's stale paused media time.
            long anchor = DisplayedFramePosition(player.Position);
            decodedSession ??= new DecodedFramePreview(item.FullPath, prefs.FFmpeg, prefs.FFprobe);
            int direction = decodedSteps.Dequeue();
            var request = new CancellationTokenSource();
            decoding = request;
            Status.Text = "Decoding frame preview with FFmpeg…";
            _ = CompleteDecodedStepAsync(decodedSession, request, anchor, decodedFrame?.Index, direction);
            return;
        }
        TickNativeFrames(state);
    }

    private async Task CompleteDecodedStepAsync(DecodedFramePreview session, CancellationTokenSource request,
        long anchor, int? current, int direction)
    {
        try
        {
            var still = await session.StepAsync(anchor, current, direction, request.Token);
            if (!ReferenceEquals(decoding, request)) return;
            ShowDecodedPreview(still.Image);
            decodedFrame = still;
            frameClock.Reset();
            SetDisplayedPosition(PlaybackMath.Clamp(still.Position, duration)); MarkSessionDirty();
            Status.Text = $"FFmpeg frame preview · {still.Index + 1:N0}/{still.Count:N0} · Play or scrub to return to VLC";
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(decoding, request)) return;
            decodedSteps.Clear();
            if (decodedFrame is null) decodedSession = null;
            // Keep the last successfully displayed frame (or native estimate)
            // unchanged if decoding fails, rather than moving only the clock.
            Error("Frame preview: " + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(decoding, request))
            {
                decoding = null;
                decodeRequestedAt = Environment.TickCount64;
                RefreshControls();
            }
            request.Dispose();
        }
    }
    private void RequestForwardFrame()
    {
        if (queueBusy || player is null || !loadedRecording || !clipSeekable || dragging) return;
        if (previewHandoff) return;
        if (decodedSession is not null || decoding is not null || decodedSteps.Count > 0)
        { RequestDecodedStep(1); return; }
        if (!player.CanNextFrame)
        {
            Step(PlaybackMath.FrameMilliseconds(player.Fps), true);
            return;
        }
        if (player.State is VlcState.Ended or VlcState.Stopped or VlcState.Error) return;
        if (pendingForwardFrames == 0) frameRequestedAt = Environment.TickCount64;
        if (pendingForwardFrames < MaxPendingFrames) pendingForwardFrames++;
        // If a drag/seek was just released, let its final target settle first.
        if (scrub != ScrubPhase.Idle) restorePlaying = false;
        try
        {
            if (scrub == ScrubPhase.Idle) TickFrameSteps(player.State);
            RefreshControls();
        }
        catch (Exception ex) { CancelNativeFrames(); Error("Frame step: " + ex.Message); RefreshControls(); }
    }
    private void TickNativeFrames(VlcState state)
    {
        if (player is null || pendingForwardFrames <= 0) return;
        long now = Environment.TickCount64;
        if (state is VlcState.Ended or VlcState.Stopped or VlcState.Error)
        { CancelNativeFrames(); return; }
        if (now - frameRequestedAt >= 2500)
        { CancelNativeFrames(); Error("VLC did not settle for frame stepping. Try again."); return; }
        if (now < frameSettleUntil) return;
        if (state == VlcState.Playing)
        {
            player.Pause(true);
            return;
        }
        if (state != VlcState.Paused) return;
        long anchor = player.Position;
        float fps = player.Fps;
        player.NextFrame();
        pendingForwardFrames--;
        frameRequestedAt = now;
        frameSettleUntil = now + FrameSettleMs;
        // The native call is asynchronous, and VLC may keep reporting the
        // old paused media time. Advance only for a dispatched native step
        // (not queued clicks). Keep the fractional estimate until an explicit
        // seek/play/reset, and never issue a corrective seek for this display.
        SetDisplayedPosition(frameClock.Advance(anchor, fps, duration)); MarkSessionDirty();
        Status.Text = "Frame step · estimated position from recording frame rate";
    }
    private void MuteClick(object s, RoutedEventArgs e) => ToggleMute();
    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (!initialized || queueBusy || Keyboard.FocusedElement is TextBoxBase) return;
        // Menu navigation and access keys must not trigger timeline/edit shortcuts.
        if (Keyboard.FocusedElement is MenuItem || MainMenu.IsKeyboardFocusWithin ||
            MainMenu.Items.OfType<MenuItem>().Any(item => item.IsSubmenuOpen)) return;
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (ctrl && e.Key == Key.N) { NewSessionClick(this, e); e.Handled = true; return; }
        if (ctrl && e.Key == Key.O) { OpenSessionClick(this, e); e.Handled = true; return; }
        if (e.Key == Key.S && (ctrl || Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
        { SaveSession(!ctrl); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Z) { ApplyHistory(false); e.Handled = true; return; }
        if ((ctrl && e.Key == Key.Y) || (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z))
        { ApplyHistory(true); e.Handled = true; return; }
        // Preserve normal ComboBox navigation while a selector is open.
        if (Keyboard.FocusedElement is ComboBoxItem || BufferBox.IsDropDownOpen || GapBox.IsDropDownOpen || OrderBox.IsDropDownOpen) return;
        if (Keyboard.Modifiers == ModifierKeys.Alt && (e.SystemKey is Key.Up or Key.Down)) { MoveSelected(e.SystemKey == Key.Down); e.Handled = true; return; }
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            if (e.Key is Key.Enter or Key.X)
            {
                ReviewCurrent(e.Key == Key.Enter ? ReviewDecision.Approved : ReviewDecision.Excluded);
                e.Handled = true; return;
            }
            EditAction? action = e.Key switch
            {
                Key.A => EditAction.Arrival, Key.D => EditAction.Departure, Key.I => EditAction.GapStart,
                Key.O => EditAction.GapEnd, Key.G => EditAction.NewGap, Key.R => EditAction.Reset, _ => null
            };
            if (action is EditAction edit) { ApplyEdit(edit); e.Handled = true; return; }
            if (e.Key == Key.OemComma || e.Key == Key.OemPeriod)
            {
                if (e.Key == Key.OemPeriod) RequestForwardFrame();
                else RequestBackwardFrame();
                e.Handled = true; return;
            }
        }
        if (ctrl && e.Key is Key.Left or Key.Right) Navigate(e.Key == Key.Left ? -1 : 1);
        else if (Keyboard.Modifiers != ModifierKeys.None) return;
        else if (e.Key == Key.Space && Keyboard.FocusedElement is not Button) TogglePlay();
        else if (e.Key == Key.Left) Step(-1000, false);
        else if (e.Key == Key.Right) Step(1000, false);
        else if (e.Key == Key.M) ToggleMute();
        else return;
        e.Handled = true;
    }
    private void EnsureCurrentPlan()
    {
        if (activeRecording is not Recording item || duration <= 0) return;
        if (!plans.TryGetValue(item.FullPath, out var plan))
        {
            plans[item.FullPath] = new EditPlan { Length = duration, BufferSeconds = DefaultBuffer };
            MarkSessionDirty(); RefreshPlanUI();
        }
        else if (plan.Length == 0 && restoredPlanPaths.Contains(item.FullPath))
        { plans[item.FullPath] = plan with { Length = duration }; MarkSessionDirty(); RefreshPlanUI(); }
        else if (!restoredPlanPaths.Contains(item.FullPath) && !plan.Touched && !plan.HasMarks && (plan.Length != duration || plan.BufferSeconds != DefaultBuffer))
        {
            plans[item.FullPath] = plan with { Length = duration, BufferSeconds = DefaultBuffer }; MarkSessionDirty();
            RefreshPlanUI();
        }
        else if (displayedPlan != plan || displayedDuration != duration || displayedLoaded != loadedRecording)
        {
            RefreshPlanUI();
        }
    }

    private void RefreshPlanUI()
    {
        var plan = CurrentPlan;
        displayedPlan = plan; displayedDuration = duration; displayedLoaded = loadedRecording;
        updatingPlanControls = true;
        BufferBox.SelectedIndex = plan?.BufferSeconds ?? DefaultBuffer;
        GapBox.Items.Clear();
        GapBox.Items.Add("New gap");
        if (plan is not null)
            for (int i = 0; i < plan.Gaps.Length; i++) GapBox.Items.Add($"Gap {i + 1}");
        GapBox.SelectedIndex = (plan?.ActiveGap ?? -1) + 1;
        updatingPlanControls = false;
        PlanTimeline.Plan = loadedRecording && plan?.Length == duration ? plan : null;
        PlanSummary.ToolTip = null;
        if (plan is null) PlanSummary.Text = "No editing plan";
        else if (loadedRecording && plan.Length != duration)
            PlanSummary.Text = "Duration changed — editing blocked. Original draft preserved.";
        else
        {
            var segments = plan.Segments();
            long kept = plan.Decision == ReviewDecision.Excluded ? 0 : segments.Sum(x => x.Length);
            PlanSummary.ToolTip = $"Arrival: {(plan.Arrival is long a ? Format(a) : "Not set")} · Departure: {(plan.Departure is long d ? Format(d) : "Not set")}" +
                (plan.IsActiveGapValid ? $" · Gap {plan.ActiveGap + 1}: {Format(plan.Gaps[plan.ActiveGap].Start)}–{Format(plan.Gaps[plan.ActiveGap].End)}" : "");
            PlanSummary.Text = $"{plan.Kind} · Keep {Format(kept)}  ·  Omit {Format(plan.Length - kept)}  ·  {(plan.Decision == ReviewDecision.Excluded ? 0 : segments.Count)} segment(s)" +
                (plan.PendingGap is long pending ? $"  ·  Gap start: {Format(pending)} (unfinished)" : "");
        }
        string undoLabel = history.Peek(false) is { } undo ? $"Undo {undo.Action}" : "Undo";
        string redoLabel = history.Peek(true) is { } redo ? $"Redo {redo.Action}" : "Redo";
        UndoButton.ToolTip = undoLabel + " (Ctrl+Z)";
        RedoButton.ToolTip = redoLabel + " (Ctrl+Y)";
        UndoMenu.Header = "_" + undoLabel;
        RedoMenu.Header = "_" + redoLabel;
        RefreshReviewSummary();
        UpdateEditAvailability();
    }
    private void UpdateEditAvailability()
    {
        bool edit = CanEdit;
        var plan = CurrentPlan;
        ArrivalButton.IsEnabled = DepartureButton.IsEnabled = GapStartButton.IsEnabled =
            GapEndButton.IsEnabled = NewGapButton.IsEnabled = ResetButton.IsEnabled = BufferBox.IsEnabled = edit;
        GapBox.IsEnabled = edit && plan?.PendingGap is null;
        RemoveGapButton.IsEnabled = edit && plan?.IsActiveGapValid == true;
        AcceptButton.IsEnabled = ExcludeButton.IsEnabled = edit && !dragging;
        ReopenButton.IsEnabled = !queueBusy && plan is { Decision: not ReviewDecision.Pending };
        UndoMenu.IsEnabled = UndoButton.IsEnabled = initialized && !queueBusy && !dragging && history.Peek(false) is not null;
        RedoMenu.IsEnabled = RedoButton.IsEnabled = initialized && !queueBusy && !dragging && history.Peek(true) is not null;
        UpdateCompileControls();
    }
    private void EditClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string action } && Enum.TryParse<EditAction>(action, out var edit)) ApplyEdit(edit);
    }
    private void BufferChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || updatingPlanControls || BufferBox.SelectedIndex < 0) return;
        ApplyEdit(EditAction.Buffer, BufferBox.SelectedIndex);
    }
    private void GapChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || updatingPlanControls || !CanEdit || GapBox.SelectedIndex < 0 ||
            activeRecording is not Recording item || CurrentPlan is not { } plan) return;
        if (plan.TrySelectGap(GapBox.SelectedIndex - 1, out var next))
        {
            plans[item.FullPath] = next; MarkSessionDirty(); RefreshPlanUI();
        }
        else { RefreshPlanUI(); Error("Finish the pending gap or use New gap to discard its unfinished start."); }
    }
    private static string EditLabel(EditAction action) => action switch
    {
        EditAction.Arrival => "Mark Arrival", EditAction.Departure => "Mark Departure",
        EditAction.GapStart => "Mark Gap Start", EditAction.GapEnd => "Mark Gap End",
        EditAction.NewGap => "New Gap", EditAction.RemoveGap => "Remove Gap",
        EditAction.Reset => "Reset Changes", EditAction.Buffer => "Change Buffer", _ => "Edit"
    };
    private void ApplyEdit(EditAction action, int buffer = 0)
    {
        if (!CanEdit || dragging || activeRecording is not Recording item || CurrentPlan is not { } before)
        { RefreshPlanUI(); return; }
        // As in v1.x, mark the requested timeline position during a pending seek.
        long position = PlaybackMath.Clamp((long)Timeline.Value, duration);
        long value = action == EditAction.Buffer ? buffer : position;
        if (!before.TryEdit(action, value, out var after, out var error))
        { RefreshPlanUI(); Error(error); return; }
        int? oldDefault = action == EditAction.Buffer ? DefaultBuffer : null;
        int? newDefault = action == EditAction.Buffer ? buffer : null;
        if (after != before || oldDefault != newDefault)
        {
            plans[item.FullPath] = after;
            history.Push(new PlanEdit(item.FullPath, EditLabel(action), position, before, after, oldDefault, newDefault)); MarkSessionDirty(true);
            if (newDefault is int seconds)
            {
                prefs = prefs with { BufferSeconds = seconds }; SaveSettings();
            }
            RefreshPlanUI();
            Status.Text = $"{EditLabel(action)} · draft updated";
            if (after.PendingGap is not null) Status.Text += " · mark Gap end (O)";
        }
    }
    private void UndoClick(object sender, RoutedEventArgs e) => ApplyHistory(false);
    private void RedoClick(object sender, RoutedEventArgs e) => ApplyHistory(true);
    private void ApplyHistory(bool redo)
    {
        if (!initialized || queueBusy || dragging || history.Peek(redo) is not { } change) return;
        if (change is QueueEdit queueEdit) { ApplyQueueHistory(queueEdit, redo); return; }
        if (change is not PlanEdit entry) return;
        int index = -1;
        for (int i = 0; i < recordings.Count; i++)
            if (string.Equals(recordings[i].FullPath, entry.Path, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        if (index < 0 || !plans.TryGetValue(entry.Path, out var current)) return;
        var restored = redo ? entry.After : entry.Before;
        // Explicit edits must never be silently reinstated against a different media duration.
        if (current.Length != restored.Length || (CurrentIndex == index && loadedRecording && duration != restored.Length))
        { Error("Recording duration changed. Cannot safely restore this edit."); return; }
        plans[entry.Path] = restored;
        if ((redo ? entry.AfterDefaultBuffer : entry.BeforeDefaultBuffer) is int seconds)
        { prefs = prefs with { BufferSeconds = seconds }; SaveSettings(); }
        history.Commit(redo); MarkSessionDirty(true);
        if (redo && entry.Advance && index + 1 < recordings.Count)
        { historyResume = null; SelectCurrent(index + 1); }
        else if (CurrentIndex != index)
        {
            historyResume = (entry.Path, entry.Position);
            SelectCurrent(index);
        }
        else if (!loadedRecording) historyResume = (entry.Path, entry.Position);
        else if (entry.Advance) RequestSeek(entry.Position, true);
        RefreshPlanUI();
        Status.Text = $"{(redo ? "Redo" : "Undo")} {entry.Action} · {recordings[index].Name}";
    }

    private void ExitClick(object sender, RoutedEventArgs e) => Close();

    private void ShortcutsClick(object sender, RoutedEventArgs e) =>
        ThemedDialog.Show(this,
            "Playback\nSpace — Play / Pause (when not on a button)\nLeft / Right — Seek 1 second\nComma — Previous frame (FFmpeg/FFprobe frame preview)\nPeriod — Next frame (VLC or active FFmpeg preview)\nPlay or scrub — Return to VLC from frame preview\nCtrl+Left / Ctrl+Right — Previous / Next recording\nM — Mute / Unmute\n\nEditing\nA — Arrival\nD — Departure\nI — Gap start\nO — Gap end\nG — New gap\nR — Reset changes\nCtrl+Z — Undo\nCtrl+Y or Ctrl+Shift+Z — Redo\nEnter — Accept and next\nX — Exclude and next\n\nQueue\nCtrl/Shift+click — Multi-select\nAlt+Up / Alt+Down — Move in manual order\nDrag row grip — Reorder selected recordings in manual mode\n\nSessions\nCtrl+N — New\nCtrl+O — Open\nCtrl+S — Save\nCtrl+Shift+S — Save As",
            "Keyboard shortcuts", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);

    private void ThemeClick(object s, RoutedEventArgs e)
    {
        settings = settings with { DarkMode = !settings.DarkMode };
        ThemeManager.Apply(settings.DarkMode); PlanTimeline.InvalidateVisual(); RefreshLabels(); SaveSettings();
    }
    private void SettingsClick(object s, RoutedEventArgs e)
    {
        if (queueBusy) return;
        var dialog = new EditorSettingsWindow(this, prefs);
        if (dialog.ShowDialog() != true) return;
        bool changed = !string.Equals(prefs.VlcFolder, dialog.Result.VlcFolder, StringComparison.OrdinalIgnoreCase);
        bool toolsChanged = !string.Equals(prefs.FFmpeg, dialog.Result.FFmpeg, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(prefs.FFprobe, dialog.Result.FFprobe, StringComparison.OrdinalIgnoreCase);
        prefs = dialog.Result;
        if (changed || player is null) InitializeVlc();
        else if (toolsChanged && decodedSession is not null)
        {
            var position = decodedFrame?.Position ?? (long)Timeline.Value;
            RequestSeek(position, true);
        }
        SaveSettings(); RefreshLabels();
    }
    private void SelectOutput(object s, RoutedEventArgs e)
    {
        if (queueBusy) return;
        var dialog = new OpenFolderDialog { Title = "Select output folder" };
        if (Directory.Exists(prefs.OutputFolder)) dialog.InitialDirectory = prefs.OutputFolder;
        if (dialog.ShowDialog(this) != true) return;
        prefs = prefs with { OutputFolder = dialog.FolderName }; MarkSessionDirty(true); RefreshLabels(); SaveSettings();
    }
    private void OpenOutput(object s, RoutedEventArgs e)
    {
        if (!Directory.Exists(prefs.OutputFolder)) { Error("Select an existing output folder first."); return; }
        try { Process.Start(new ProcessStartInfo(prefs.OutputFolder) { UseShellExecute = true }); }
        catch (Exception ex) { Error(ex.Message); }
    }
    private void AboutClick(object s, RoutedEventArgs e) =>
        ThemedDialog.Show(this, $"TrailCam Editor {BuildInfo.EditorVersion}\nPart of TrailCam Suite\n\nReview and compile trail camera recordings.\n\nDesigned and developed by Bryan Hochstrasser in collaboration with ChatGPT.\nCopyright © 2026 Bryan Hochstrasser\nLicensed under the MIT License.\n\nBuilt with C# / WPF and .NET 11.\nUses separately licensed VLC, FFmpeg and FFprobe.\n\nProject: https://github.com/bhochstrasser/TrailCam-Suite",
            "About TrailCam Editor", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);
}
