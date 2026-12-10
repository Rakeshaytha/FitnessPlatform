using System.Globalization;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutAnalyticsPlot(IReadOnlyList<WorkoutAnalyticsPoint> points,
    WorkoutAnalyticsMetric metric, decimal scale, string dateFormat = "d MMM", Color? selectedColor = null, Color? barColor = null, Func<decimal, string>? axisLabel = null,
    Color? axisColor = null, Color? gridColor = null, bool gradient = false) : IDrawable
{
    private const float AxisWidth = 54;
    private const float Top = 14;
    private const float Bottom = 26;
    private static readonly Color GridColor = Color.FromArgb("#303848");
    private static readonly Color AxisColor = Color.FromArgb("#A3AEC0");
    private static readonly Color BarColor = Color.FromArgb("#287292");
    private static readonly Color SelectedColor = Color.FromArgb("#38BDF8");

    public int SelectedIndex { get; set; } = points.Count - 1;
    public double MinimumWidth => AxisWidth + Math.Max(220, points.Count * 42);

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var width = dirtyRect.Width - AxisWidth;
        var height = dirtyRect.Height - Top - Bottom;
        if (width <= 0 || height <= 0)
            return;

        canvas.FontSize = 10;
        canvas.FontColor = axisColor ?? AxisColor;
        canvas.StrokeColor = gridColor ?? GridColor;
        canvas.StrokeSize = 1;
        for (var tick = 0; tick <= 2; tick++)
        {
            var y = Top + height * tick / 2;
            canvas.DrawLine(AxisWidth, y, dirtyRect.Width, y);
            var value = scale * (2 - tick) / 2;
            canvas.DrawString(axisLabel?.Invoke(value) ?? value.ToString("0.##", CultureInfo.CurrentCulture), 0, y - 8, AxisWidth - 6, 16,
                HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        var slot = width / points.Count;
        var barWidth = Math.Min(40, slot * .58f);
        for (var index = 0; index < points.Count; index++)
        {
            var point = points[index];
            var x = AxisWidth + slot * index;
            var barHeight = Math.Max(2, (float)(point.Totals.Value(metric)!.Value / scale) * height);
            canvas.FillColor = index == SelectedIndex ? selectedColor ?? SelectedColor : barColor ?? BarColor;
            var bar = new RectF(x + (slot - barWidth) / 2, Top + height - barHeight, barWidth, barHeight);
            if (gradient)
            {
                var top = Color.FromArgb(index == SelectedIndex ? "#C6F432" : "#80D790");
                var paint = new LinearGradientPaint
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                    GradientStops = [new PaintGradientStop(0, top), new PaintGradientStop(1, Color.FromArgb("#279FD0"))]
                };
                canvas.SetFillPaint(paint, bar);
            }
            canvas.FillRoundedRectangle(bar.X, bar.Y, bar.Width, bar.Height, gradient ? 5 : 2);
            canvas.DrawString(point.PeriodStart.ToString(dateFormat), x, Top + height + 5, slot, 17,
                HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
