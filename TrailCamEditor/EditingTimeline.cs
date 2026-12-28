using System.Globalization;
using System.Windows;
using System.Windows.Media;
using TrailCam.Shared.Editor;

namespace TrailCamEditor;

// Paint the plan below the native WPF Slider's hit-testable track; both use
// the same thumb width so markers and mouse coordinates stay aligned.
public sealed class EditingTimeline : FrameworkElement
{
    public static readonly DependencyProperty PlanProperty = DependencyProperty.Register(
        nameof(Plan), typeof(EditPlan), typeof(EditingTimeline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public EditPlan? Plan
    {
        get => (EditPlan?)GetValue(PlanProperty);
        set => SetValue(PlanProperty, value);
    }

    public const double ThumbWidth = 14;
    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(EditingTimeline),
        new FrameworkPropertyMetadata(0d, (d, _) =>
        {
            var timeline = (EditingTimeline)d;
            if (timeline.Plan?.PendingGap is not null) timeline.InvalidateVisual();
        }));
    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    private static readonly Brush Preview = Frozen("#69B9DC");
    private static readonly Brush Keep = Frozen("#267C5B"), Omit = Frozen("#85474A");
    private static readonly Brush Start = Frozen("#52C8F0"), End = Frozen("#FFD16B");
    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze(); return brush;
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth - ThumbWidth;
        if (width <= 0) return;
        const double left = ThumbWidth / 2, top = 6, barHeight = 20;
        var muted = TryFindResource("MutedBrush") as Brush ?? Brushes.Gray;
        var border = TryFindResource("BorderBrush") as Brush ?? Brushes.Gray;
        var background = TryFindResource("SurfaceBrush") as Brush ?? Brushes.Gray;
        dc.DrawRoundedRectangle(Plan is { Length: > 0 } ? Omit : background, new Pen(border, 1),
            new Rect(left, top, width, barHeight), 2, 2);
        if (Plan is not { Length: > 0 } plan) return;
        double X(long time) => left + width * Math.Clamp((double)time / plan.Length, 0, 1);
        if (plan.Decision != ReviewDecision.Excluded)
        {
            foreach (var segment in plan.Segments())
                dc.DrawRectangle(Keep, null, new Rect(X(segment.Start), top, X(segment.End) - X(segment.Start), barHeight));
            if (plan.PendingGap is not null && double.IsFinite(Position))
                foreach (var segment in plan.PendingPreview((long)Position))
                    dc.DrawRectangle(Preview, null, new Rect(X(segment.Start), top, X(segment.End) - X(segment.Start), barHeight));
        }
        void Marker(long? time, Brush color, bool active = false)
        {
            if (time is not long t) return;
            var pen = new Pen(color, active ? 3 : 2);
            dc.DrawLine(pen, new Point(X(t), 3), new Point(X(t), 29));
        }
        Marker(plan.Arrival, Start); Marker(plan.Departure, End);
        for (int i = 0; i < plan.Gaps.Length; i++)
        {
            Marker(plan.Gaps[i].Start, Start, i == plan.ActiveGap);
            Marker(plan.Gaps[i].End, End, i == plan.ActiveGap);
        }
        Marker(plan.PendingGap, Start, true);
        // Choose readable ticks even when a long clip or small window is selected.
        long step = 5000;
        while (plan.Length / (double)step > Math.Max(1, width / 65)) step *= 2;
        var tickPen = new Pen(muted, 1);
        var font = new Typeface("Segoe UI");
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (long t = 0; t <= plan.Length; t += step)
        {
            double x = X(t);
            dc.DrawLine(tickPen, new Point(x, 27), new Point(x, 31));
            string label = t / 1000 + "s";
            var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                font, 10, muted, pixelsPerDip);
            dc.DrawText(text, new Point(Math.Clamp(x - text.Width / 2, 0, Math.Max(0, ActualWidth - text.Width)), 32));
        }
    }
}
