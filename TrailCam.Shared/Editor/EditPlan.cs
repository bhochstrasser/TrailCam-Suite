using System.Collections.Immutable;

namespace TrailCam.Shared.Editor;

public readonly record struct EditInterval(long Start, long End)
{
    public long Length => End - Start;
}

public enum ReviewDecision { Pending, Approved, Excluded }
public enum ReviewKind { Pending, Full, Trimmed, Split, Excluded }

public enum EditAction { Arrival, Departure, GapStart, GapEnd, NewGap, RemoveGap, Reset, Buffer }

// Immutable, millisecond-based edit model. Raw marks are retained independently
// of the buffer so adjusting it is reversible without losing original marks.
public sealed record EditPlan
{
    public long Length { get; init; }
    public int BufferSeconds { get; init; } = 2;
    public long? Arrival { get; init; }
    public long? Departure { get; init; }
    public long? PendingGap { get; init; }
    public int ActiveGap { get; init; } = -1;
    public ImmutableArray<EditInterval> Gaps { get; init; } = ImmutableArray<EditInterval>.Empty;
    public bool Touched { get; init; }
    public ReviewDecision Decision { get; init; }
    public ReviewKind Kind
    {
        get
        {
            if (Decision == ReviewDecision.Pending) return ReviewKind.Pending;
            if (Decision == ReviewDecision.Excluded) return ReviewKind.Excluded;
            var segments = Segments();
            return segments.Count > 1 ? ReviewKind.Split :
                segments.Count == 1 && segments[0].Length == Length ? ReviewKind.Full : ReviewKind.Trimmed;
        }
    }

    public bool TryReview(ReviewDecision decision, out EditPlan next, out string error)
    {
        next = this; error = "";
        if (decision == ReviewDecision.Approved && (Length <= 0 || PendingGap.HasValue || Segments().Count == 0))
        { error = "Finish or reset the pending gap before accepting; at least one retained segment is required."; return false; }
        if (decision != ReviewDecision.Pending && Length <= 0)
        { error = "Load the recording before reviewing."; return false; }
        if (decision != Decision) next = this with { Decision = decision, Touched = true };
        return true;
    }

    public long BufferMilliseconds => 1000L * BufferSeconds;
    public bool HasMarks => Arrival.HasValue || Departure.HasValue || PendingGap.HasValue || !Gaps.IsEmpty;
    public bool IsActiveGapValid => ActiveGap >= 0 && ActiveGap < Gaps.Length;
    public IReadOnlyList<EditInterval> Segments()
    {
        if (Length <= 0) return Array.Empty<EditInterval>();
        long b = BufferMilliseconds;
        long start = Arrival is long a ? Math.Max(0, a - b) : 0;
        long end = Departure is long d ? Math.Min(Length, d + b) : Length;
        if (end <= start) return Array.Empty<EditInterval>();
        var removed = Gaps.Select(g => new EditInterval(Math.Max(start, g.Start + b), Math.Min(end, g.End - b)))
            .Where(g => g.End > g.Start).OrderBy(g => g.Start);
        var result = new List<EditInterval>();
        long cursor = start;
        foreach (var gap in removed)
        {
            if (gap.Start > cursor) result.Add(new(cursor, gap.Start));
            cursor = Math.Max(cursor, gap.End);
        }
        if (cursor < end) result.Add(new(cursor, end));
        return result;
    }

    // Preview only the still-retained portions of the raw pending gap.
    // The buffer is applied when the end is committed; this never modifies the plan.
    public IReadOnlyList<EditInterval> PendingPreview(long position)
    {
        if (PendingGap is not long start || Length <= 0 || position <= start)
            return Array.Empty<EditInterval>();
        long end = Math.Min(Length, position);
        return Segments().Select(s => new EditInterval(Math.Max(s.Start, start), Math.Min(s.End, end)))
            .Where(s => s.End > s.Start).ToArray();
    }

    public bool TrySelectGap(int index, out EditPlan next)
    {
        next = this;
        if (index < -1 || index >= Gaps.Length || PendingGap.HasValue) return false;
        next = this with { ActiveGap = index };
        return true;
    }

    public bool TryEdit(EditAction action, long value, out EditPlan next, out string error)
    {
        next = this; error = "";
        if (Length <= 0) { error = "Recording duration is not available."; return false; }
        if ((action is EditAction.Arrival or EditAction.Departure or EditAction.GapStart or EditAction.GapEnd)
            && (value < 0 || value > Length))
        { error = "Marker is outside the recording."; return false; }

        EditPlan candidate = this;
        switch (action)
        {
            case EditAction.Arrival:
                candidate = this with { Arrival = value }; break;
            case EditAction.Departure:
                candidate = this with { Departure = value }; break;
            case EditAction.GapStart:
                if (IsActiveGapValid)
                {
                    var g = Gaps[ActiveGap];
                    if (value >= g.End) { error = "Gap start must be before its end."; return false; }
                    if (value != g.Start) candidate = this with { Gaps = Gaps.SetItem(ActiveGap, g with { Start = value }) };
                }
                else candidate = this with { PendingGap = value };
                break;
            case EditAction.GapEnd:
                if (IsActiveGapValid)
                {
                    var g = Gaps[ActiveGap];
                    if (value <= g.Start) { error = "Gap end must be after its start."; return false; }
                    if (value != g.End) candidate = this with { Gaps = Gaps.SetItem(ActiveGap, g with { End = value }) };
                }
                else
                {
                    if (PendingGap is not long start || value <= start)
                    { error = "Mark a gap start before its end."; return false; }
                    if (Gaps.Length >= 1000) { error = "Maximum of 1,000 gaps per recording."; return false; }
                    candidate = this with { Gaps = Gaps.Add(new(start, value)), ActiveGap = Gaps.Length, PendingGap = null };
                }
                break;
            case EditAction.NewGap:
                candidate = this with { ActiveGap = -1, PendingGap = null }; break;
            case EditAction.RemoveGap:
                if (!IsActiveGapValid) { error = "Select an existing gap first."; return false; }
                candidate = this with { Gaps = Gaps.RemoveAt(ActiveGap), ActiveGap = -1, PendingGap = null }; break;
            case EditAction.Reset:
                if (HasMarks || ActiveGap >= 0 || Decision != ReviewDecision.Pending)
                    candidate = this with { Arrival = null, Departure = null, PendingGap = null, ActiveGap = -1,
                        Gaps = ImmutableArray<EditInterval>.Empty, Decision = ReviewDecision.Pending };
                break;
            case EditAction.Buffer:
                if (value < 0 || value > 5) { error = "Buffer must be 0–5 seconds."; return false; }
                candidate = this with { BufferSeconds = (int)value }; break;
            default:
                error = "Unknown edit."; return false;
        }
        if (candidate == this) return true;
        if (candidate.Segments().Count == 0)
        { error = "That change would omit the entire recording. Adjust the boundary or buffer."; return false; }
        next = candidate with { Touched = true, Decision = ReviewDecision.Pending };
        return true;
    }
}

public abstract record HistoryEntry(string Action);

public sealed record PlanEdit(string Path, string Action, long Position, EditPlan Before, EditPlan After,
    int? BeforeDefaultBuffer = null, int? AfterDefaultBuffer = null, bool Advance = false) : HistoryEntry(Action);

// Plan changes store only the affected immutable plan; queue changes store path-order snapshots and removed plans. No media frames.
public sealed class EditHistory
{
    public const int Limit = 100;
    private readonly List<HistoryEntry> edits = new();
    private int cursor;
    public HistoryEntry? Peek(bool redo) => redo ? (cursor < edits.Count ? edits[cursor] : null)
        : (cursor > 0 ? edits[cursor - 1] : null);
    public void Push(HistoryEntry edit)
    {
        if (cursor < edits.Count) edits.RemoveRange(cursor, edits.Count - cursor);
        edits.Add(edit);
        if (edits.Count > Limit) edits.RemoveAt(0);
        cursor = edits.Count;
    }
    public void Commit(bool redo) { if (Peek(redo) is not null) cursor += redo ? 1 : -1; }
    public void Clear() { edits.Clear(); cursor = 0; }
}
