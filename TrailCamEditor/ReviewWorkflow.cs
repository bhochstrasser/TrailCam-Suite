using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using TrailCam.Shared.Editor;
using TrailCam.UI;

namespace TrailCamEditor;

public partial class MainWindow
{
    private Recording? activeRecording;
    private int CurrentIndex => activeRecording is null ? -1 : activeRecording.Number - 1;
    private QueueOrder queueOrder = QueueOrder.Name;
    private bool updatingQueue, queueBusy;
    private readonly Dictionary<string, DateTime> calendarDates = new(ReviewQueue.Paths);
    private readonly Dictionary<string, long> fileSizes = new(ReviewQueue.Paths);
    private BatchStatistics batch = BatchStatistics.Calculate(Array.Empty<string>(), new Dictionary<string, EditPlan>());
    private Point? dragOrigin;
    private const string QueueDragFormat = "TrailCamEditor.QueueRows";
    private long reviewTick, reviewMs;
    private static readonly QueueOrder[] OrderChoices = { QueueOrder.Name, QueueOrder.NameDown, QueueOrder.Date, QueueOrder.DateDown, QueueOrder.Manual };

    private string[] CurrentPaths() => recordings.Select(r => r.FullPath).ToArray();
    private string[] SelectedPaths() => Queue.SelectedItems.OfType<Recording>().Select(r => r.FullPath).ToArray();
    private QueueSnapshot SnapshotQueue() => new(CurrentPaths(), queueOrder, activeRecording?.FullPath, SelectedPaths());
    private string[]? PickRecordings(string title)
    {
        var dialog = new OpenFileDialog { Title = title, Multiselect = true,
            Filter = "MP4 recordings (*.mp4)|*.mp4", CheckFileExists = true };
        if (Directory.Exists(prefs.SourceFolder)) dialog.InitialDirectory = prefs.SourceFolder;
        return dialog.ShowDialog(this) == true ? Recording.Build(dialog.FileNames).Select(r => r.FullPath).ToArray() : null;
    }
    private void ApplyQueue(QueueSnapshot snapshot)
    {
        // Rebuild only the compact row objects. Plans and native playback remain
        // attached to the same file path, not the displayed queue number.
        updatingQueue = true;
        try
        {
            queueOrder = snapshot.Order;
            Queue.Tag = queueOrder;
            recordings = snapshot.Paths.Select((p, i) => new Recording(i + 1, p)
                { Review = plans.TryGetValue(p, out var plan) ? plan.Kind : ReviewKind.Pending, Historical=IsHistorical(p) }).ToArray();
            Queue.ItemsSource = recordings;
            var chosen = recordings.FirstOrDefault(r => ReviewQueue.Paths.Equals(r.FullPath, snapshot.Active));
            var selected = new HashSet<string>(snapshot.Selected, ReviewQueue.Paths);
            foreach (var row in recordings)
                if (selected.Contains(row.FullPath)) Queue.SelectedItems.Add(row);
            chosen ??= Queue.SelectedItems.OfType<Recording>().FirstOrDefault() ?? recordings.FirstOrDefault();
            if (chosen is not null && !Queue.SelectedItems.Contains(chosen)) Queue.SelectedItems.Add(chosen);
            OrderBox.SelectedIndex = Array.IndexOf(OrderChoices, queueOrder);
            ActivateRecording(chosen);
            RefreshLabels();
            RefreshReviewSummary();
            ScheduleCenterQueue();
        }
        finally { updatingQueue = false; }
        RefreshControls();
    }
    private void SelectCurrent(int index)
    {
        if (index < 0 || index >= recordings.Count) return;
        var next = recordings[index];
        updatingQueue = true;
        try
        {
            Queue.SelectedItems.Clear();
            Queue.SelectedItem = next;
        }
        finally { updatingQueue = false; }
        ActivateRecording(next);
    }
    private void UpdateQueueControls()
    {
        bool ready = initialized && !queueBusy && !dragging;
        bool hasRows = recordings.Count > 0;
        SelectButton.IsEnabled = AddButton.IsEnabled = ready;
        Queue.IsEnabled = !queueBusy;
        OrderBox.IsEnabled = ready && hasRows;
        RemoveButton.IsEnabled = ready && Queue.SelectedItems.Count > 0;
        MoveUp.IsEnabled = MoveDown.IsEnabled = ready && queueOrder == QueueOrder.Manual && Queue.SelectedItems.Count > 0;
        StatsMenu.IsEnabled = StatsButton.IsEnabled = CsvMenu.IsEnabled = ready && hasRows;
    }
    private void ReviewCurrent(ReviewDecision decision)
    {
        if (!CanEdit || dragging || activeRecording is not { } row || CurrentPlan is not { } before) return;
        if (!before.TryReview(decision, out var after, out var error)) { Error(error); return; }
        int index = CurrentIndex;
        bool advance = index + 1 < recordings.Count;
        if (after != before)
        {
            plans[row.FullPath] = after;
            history.Push(new PlanEdit(row.FullPath, decision == ReviewDecision.Approved ? "Accept Recording" : "Exclude Recording",
                (long)Timeline.Value, before, after, Advance: advance)); MarkSessionDirty(true);
        }
        RefreshPlanUI();
        if (advance) SelectCurrent(index + 1);
        else
            Status.Text = batch.Pending == 0
                ? "All recordings reviewed · approved runtime " + Format(batch.Kept) + " · ready to compile."
                : $"End of queue · {batch.Pending:N0} pending recording(s) remain.";
    }
    private void AcceptClick(object sender, RoutedEventArgs e) => ReviewCurrent(ReviewDecision.Approved);
    private void ExcludeClick(object sender, RoutedEventArgs e) => ReviewCurrent(ReviewDecision.Excluded);
    private void ReopenClick(object sender, RoutedEventArgs e)
    {
        if (queueBusy || dragging || activeRecording is not { } row || CurrentPlan is not { } before ||
            before.Decision == ReviewDecision.Pending) return;
        if (!before.TryReview(ReviewDecision.Pending, out var after, out _)) return;
        plans[row.FullPath] = after;
        history.Push(new PlanEdit(row.FullPath, "Reopen Recording", (long)Timeline.Value, before, after)); MarkSessionDirty(true);
        RefreshPlanUI();
        Status.Text = "Recording reopened · draft marks preserved.";
    }
    private void RefreshReviewSummary()
    {
        foreach (var row in recordings)
            row.Review = plans.TryGetValue(row.FullPath, out var p) ? p.Kind : ReviewKind.Pending;
        batch = BatchStatistics.Calculate(CurrentPaths(), plans);
        QueueHeader.Text = $"Recording queue · {batch.Reviewed:N0}/{batch.Total:N0} reviewed";
        BatchSummary.Text = $"Approved runtime: {Format(batch.Kept)} · {batch.Approved:N0} accepted · {batch.Excluded:N0} excluded";
        if(sourceHistory.Skipped>0)BatchSummary.Text+=" · History incomplete";
        BatchSummary.ToolTip = BatchSummary.Text;
        int historical=recordings.Count(r=>r.Historical);
        if(historical>0)QueueHeader.Text+=$" · {historical:N0} [H]";
    }
    private void TickReviewTime()
    {
        long now = Environment.TickCount64;
        if (reviewTick != 0 && IsActive && loadedRecording && !queueBusy && CurrentPlan?.Decision == ReviewDecision.Pending)
            reviewMs += Math.Clamp(now - reviewTick, 0, 250);
        reviewTick = now;
    }
    private void CommitQueue(QueueSnapshot before, QueueSnapshot after, string label)
    {
        if (before.Order == after.Order && before.Paths.SequenceEqual(after.Paths, ReviewQueue.Paths)) return;
        var kept = new HashSet<string>(after.Paths, ReviewQueue.Paths);
        var removed = new Dictionary<string, EditPlan>(ReviewQueue.Paths);
        foreach (string path in before.Paths.Where(p => !kept.Contains(p)))
            if (plans.Remove(path, out var plan)) removed[path] = plan;
        history.Push(new QueueEdit(label, before, after, removed));
        MarkSessionDirty(true);
        ApplyQueue(after);
        if (recordings.Count == 0) ClearRecovery();
        Status.Text = label + " · original recordings unchanged";
    }
    private void ApplyQueueHistory(QueueEdit edit, bool redo)
    {
        var snapshot = redo ? edit.After : edit.Before;
        var kept = new HashSet<string>(snapshot.Paths, ReviewQueue.Paths);
        foreach (string path in CurrentPaths().Where(p => !kept.Contains(p))) plans.Remove(path);
        if (!redo)
            foreach (var (path, plan) in edit.RemovedPlans) plans[path] = plan;
        history.Commit(redo);
        MarkSessionDirty(true);
        historyResume = null;
        ApplyQueue(snapshot);
        if (recordings.Count == 0) ClearRecovery();
        Status.Text = (redo ? "Redo " : "Undo ") + edit.Action;
    }
    private async Task<string[]> SortedAsync(string[] paths, QueueOrder order)
    {
        if (order is not (QueueOrder.Date or QueueOrder.DateDown)) return ReviewQueue.Sort(paths, order);
        // Cache the metadata keys for the lifetime of this batch; read missing
        // keys off the UI thread. No FFmpeg process or full-media scan.
        var dates = new Dictionary<string, DateTime>(calendarDates, ReviewQueue.Paths);
        var sorted = await Task.Run(() => ReviewQueue.Sort(paths, order, p =>
        {
            if (!dates.TryGetValue(p, out var time)) dates[p] = time = ReviewQueue.DateKey(p);
            return time;
        }));
        foreach (var (path, time) in dates) calendarDates[path] = time;
        return sorted;
    }
    private void SyncOrderBox()
    {
        updatingQueue = true;
        try { OrderBox.SelectedIndex = Array.IndexOf(OrderChoices, queueOrder); }
        finally { updatingQueue = false; }
    }
    private async void OrderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || updatingQueue || queueBusy || OrderBox.SelectedIndex < 0 || recordings.Count == 0) return;
        var order = OrderChoices[OrderBox.SelectedIndex];
        if (order == queueOrder) return;
        var before = SnapshotQueue();
        queueBusy = true; UpdateQueueControls(); UpdateEditAvailability();
        Status.Text = "Sorting recording queue…";
        try
        {
            var sorted = await SortedAsync(before.Paths, order);
            CommitQueue(before, before with { Paths = sorted, Order = order }, "Change queue order");
        }
        catch (Exception ex) { Error("Unable to sort queue: " + ex.Message); }
        finally { queueBusy = false; SyncOrderBox(); RefreshControls(); }
    }
    private void MoveSelected(bool down)
    {
        if (queueBusy || dragging || queueOrder != QueueOrder.Manual || Queue.SelectedItems.Count == 0) return;
        var before = SnapshotQueue();
        CommitQueue(before, before with { Paths = ReviewQueue.Move(before.Paths, before.Selected, down) }, "Move recordings");
    }
    private void MoveUpClick(object sender, RoutedEventArgs e) => MoveSelected(false);
    private void MoveDownClick(object sender, RoutedEventArgs e) => MoveSelected(true);
    private async void AddQueueClick(object sender, RoutedEventArgs e)
    {
        if (queueBusy || dragging) return;
        var picked = PickRecordings("Add recordings to queue");
        if (picked is null || picked.Length == 0) return;
        var before = SnapshotQueue();
        var all = before.Paths.Concat(picked).Distinct(ReviewQueue.Paths).ToArray();
        if (all.Length == before.Paths.Length) { Status.Text = "No new recordings to add."; return; }
        if (all.Length > ReviewQueue.Maximum) { Error("Queue limit is 20,000 recordings."); return; }
        queueBusy = true; RefreshControls(); Status.Text = "Adding recordings…";
        try
        {
            var added = all.Except(before.Paths, ReviewQueue.Paths).ToArray();
            if (!CaptureSourceFingerprints(added, out var captured)) return;
            await RefreshSourceHistoryAsync();
            if (!ConfirmHistoricalSelection(captured)) return;
            foreach (var (path, fingerprint) in captured)
                if (sourceFingerprints.TryGetValue(path, out var old) && old != fingerprint)
                    throw new IOException("A removed recording changed. Start a new session to use the modified file: " + path);
            var sorted = await SortedAsync(all, queueOrder);
            foreach (var (path, fingerprint) in captured) sourceFingerprints[path] = fingerprint;
            var active = before.Active ?? sorted.FirstOrDefault();
            var selected = before.Selected.Length > 0 ? before.Selected : active is null ? Array.Empty<string>() : new[] { active };
            CommitQueue(before, before with { Paths = sorted, Active = active, Selected = selected }, "Add recordings");
            prefs = prefs with { SourceFolder = Path.GetDirectoryName(picked[0]) ?? "" }; SaveSettings();
        }
        catch (Exception ex) { Error("Unable to add recordings: " + ex.Message); }
        finally { queueBusy = false; RefreshControls(); }
    }
    private void RemoveQueueClick(object sender, RoutedEventArgs e)
    {
        if (queueBusy || dragging || Queue.SelectedItems.Count == 0) return;
        var before = SnapshotQueue();
        var selected = new HashSet<string>(before.Selected, ReviewQueue.Paths);
        int reviewed = before.Selected.Count(p => plans.TryGetValue(p, out var plan) && plan.Decision != ReviewDecision.Pending);
        if (ThemedDialog.Show(this, $"Remove {selected.Count:N0} recording(s) from the queue?\n\n{reviewed:N0} reviewed recording(s). Original files will not be deleted. You can Undo this change.",
            "Remove recordings", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var rest = before.Paths.Where(p => !selected.Contains(p)).ToArray();
        string? active = before.Active is not null && !selected.Contains(before.Active) ? before.Active :
            rest.Length == 0 ? null : rest[Math.Clamp(CurrentIndex, 0, rest.Length - 1)];
        CommitQueue(before, before with { Paths = rest, Active = active, Selected = active is null ? Array.Empty<string>() : new[] { active } }, "Remove recordings");
    }
    private ListBoxItem? QueueContainer(DependencyObject? source) =>
        source is null ? null : ItemsControl.ContainerFromElement(Queue, source) as ListBoxItem;
    private void QueueDragStart(object sender, MouseButtonEventArgs e)
    {
        dragOrigin = null;
        if (queueOrder != QueueOrder.Manual || queueBusy || Keyboard.Modifiers != ModifierKeys.None) return;
        if (QueueContainer(e.OriginalSource as DependencyObject) is not { } row || e.GetPosition(row).X > 22) return;
        dragOrigin = e.GetPosition(Queue);
        // Clicking the visible grip of an already selected row is a grip
        // for the whole selection, not a request to collapse it before dragging.
        if (row.IsSelected && Queue.SelectedItems.Count > 1) e.Handled = true;
    }
    private void QueueDragMove(object sender, MouseEventArgs e)
    {
        if (dragOrigin is not Point start || e.LeftButton != MouseButtonState.Pressed ||
            queueBusy || queueOrder != QueueOrder.Manual) { dragOrigin = null; return; }
        var point = e.GetPosition(Queue);
        if (Math.Abs(point.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(point.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        dragOrigin = null;
        if (Queue.SelectedItems.Count > 0)
            DragDrop.DoDragDrop(Queue, new DataObject(QueueDragFormat, SelectedPaths()), DragDropEffects.Move);
    }
    private void QueueDragOver(object sender, DragEventArgs e)
    {
        e.Effects = queueOrder == QueueOrder.Manual && !queueBusy && e.Data.GetDataPresent(QueueDragFormat)
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }
    private void QueueDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (queueOrder != QueueOrder.Manual || queueBusy || e.Data.GetData(QueueDragFormat) is not string[] selected ||
            !new HashSet<string>(SelectedPaths(), ReviewQueue.Paths).SetEquals(selected)) return;
        var before = SnapshotQueue();
        int slot = before.Paths.Length;
        if (QueueContainer(e.OriginalSource as DependencyObject) is { Content: Recording row } container)
            slot = row.Number - 1 + (e.GetPosition(container).Y >= container.ActualHeight / 2 ? 1 : 0);
        CommitQueue(before, before with { Paths = ReviewQueue.Drop(before.Paths, selected, slot) }, "Move recordings");
    }
    private async Task ReadFileSizesAsync()
    {
        var missing = CurrentPaths().Where(p => !fileSizes.ContainsKey(p)).ToArray();
        if (missing.Length == 0) return;
        var sizes = await Task.Run(() =>
        {
            var result = new Dictionary<string, long>(ReviewQueue.Paths);
            foreach (var path in missing)
                try { result[path] = new FileInfo(path).Length; }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            return result;
        });
        foreach (var (path, size) in sizes) fileSizes[path] = size;
    }
    private async void StatsClick(object sender, RoutedEventArgs e)
    {
        if (recordings.Count == 0 || queueBusy) return;
        queueBusy = true; RefreshControls();
        try { await ReadFileSizesAsync(); }
        catch (Exception ex) { Error("Unable to read source sizes: " + ex.Message); }
        finally { queueBusy = false; RefreshControls(); }
        RefreshReviewSummary();
        var knownSizes = CurrentPaths().Where(fileSizes.ContainsKey).Select(p => fileSizes[p]).ToArray();
        double gib = knownSizes.Sum() / (1024d * 1024 * 1024);
        string reduction = batch.ReviewedOriginal > 0 ? $" ({100d * batch.Omitted / batch.ReviewedOriginal:0.0}%)" : "";
        ThemedDialog.Show(this,
            $"Recordings: {batch.Total:N0} · Reviewed: {batch.Reviewed:N0} · Pending: {batch.Pending:N0}\n" +
            $"Full: {batch.Full:N0} · Trimmed: {batch.Trimmed:N0} · Split: {batch.Split:N0} · Excluded: {batch.Excluded:N0}\n" +
            $"Retained segments: {batch.Segments:N0}\nPreviously compiled/exported [H]: {recordings.Count(r=>r.Historical):N0} (unreadable history records: {sourceHistory.Skipped:N0})\n\nOriginal runtime (known {batch.Known:N0}/{batch.Total:N0}): {Format(batch.Original)}\n" +
            $"Approved retained runtime: {Format(batch.Kept)}\nRemoved from reviewed footage: {Format(batch.Omitted)}{reduction}\n" +
            $"\nApproximate foreground review time: {Format(reviewMs)}\n" +
            $"Source size: {gib:0.00} GiB (known {knownSizes.Length:N0}/{batch.Total:N0})" + FinalizationStats(knownSizes) + "\n\n" +
            "Pending clips are not included in approved runtime. Source durations are discovered when opened.",
            "Batch statistics", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);
    }
    private async void CsvClick(object sender, RoutedEventArgs e)
    {
        if (recordings.Count == 0 || queueBusy) return;
        var dialog = new SaveFileDialog { Title = "Export batch CSV", Filter = "CSV reports (*.csv)|*.csv",
            DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true, FileName = "TrailCam-batch-report.csv" };
        if (Directory.Exists(prefs.OutputFolder)) dialog.InitialDirectory = prefs.OutputFolder;
        if (dialog.ShowDialog(this) != true) return;
        string temp = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        queueBusy = true; RefreshControls();
        try
        {
            if (!string.Equals(Path.GetExtension(dialog.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a .csv file.");
            await ReadFileSizesAsync();
            File.WriteAllText(temp, BatchStatistics.Csv(CurrentPaths(), plans, prefs.OutputFolder, fileSizes, reviewMs), new UTF8Encoding(true));
            File.Move(temp, dialog.FileName, true);
            Status.Text = "CSV exported: " + dialog.FileName;
        }
        catch (Exception ex) { Error("CSV export failed: " + ex.Message); }
        finally { queueBusy = false; RefreshControls(); try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
