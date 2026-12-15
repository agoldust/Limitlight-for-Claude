using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClaudeUsageMonitor.Models;

namespace ClaudeUsageMonitor.Controls;

/// <summary>
/// Two stacked time charts: percent of each limit used (top) and its pace in percent per hour (bottom).
/// Drawn by hand like the dashboard's other charts. Hover shows the values at that time.
/// </summary>
public sealed class HistoryChart : FrameworkElement
{
    private const double LeftMargin = 44, RightMargin = 8, TopMargin = 6, BottomAxis = 20, PanelGap = 18;

    private readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };
    private IReadOnlyList<(HistorySeries Series, Brush Brush)> _series = [];
    private DateTimeOffset _from, _to;
    private double _hoverX = double.NaN;

    /// <summary>Creates the chart.</summary>
    public HistoryChart()
    {
        ToolTip = _tip;
        ToolTipService.SetInitialShowDelay(this, 0);
        ToolTipService.SetShowDuration(this, int.MaxValue);
        MouseMove += (_, e) => { _hoverX = e.GetPosition(this).X; _tip.Content = TipText(); InvalidateVisual(); };
        MouseLeave += (_, _) => { _hoverX = double.NaN; InvalidateVisual(); };
    }

    /// <summary>Sets what to draw. Hidden limits are simply left out of <paramref name="series"/>.</summary>
    /// <param name="series">The visible series with their colors.</param>
    /// <param name="from">Left edge of the time axis.</param>
    /// <param name="to">Right edge of the time axis.</param>
    public void SetData(IReadOnlyList<(HistorySeries Series, Brush Brush)> series, DateTimeOffset from, DateTimeOffset to)
    {
        _series = series;
        _from = from;
        _to = to > from ? to : from.AddMinutes(1);
        InvalidateVisual();
    }

    private double PlotWidth => Math.Max(1, ActualWidth - LeftMargin - RightMargin);
    private double TopHeight => Math.Max(10, (ActualHeight - TopMargin - BottomAxis - PanelGap) * 0.6);
    private double BottomTop => TopMargin + TopHeight + PanelGap;
    private double BottomHeight => Math.Max(10, ActualHeight - BottomTop - BottomAxis);

    private double XOf(DateTimeOffset t) => LeftMargin + (t - _from).TotalSeconds / (_to - _from).TotalSeconds * PlotWidth;

    private double MaxRate()
    {
        var max = _series.SelectMany(s => s.Series.Points).Where(p => !double.IsNaN(p.Rate)).Select(p => p.Rate).DefaultIfEmpty(0).Max();
        return max <= 1 ? 1 : Math.Ceiling(max / 5) * 5;
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        // A transparent fill so the whole area takes mouse input.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var muted = (Brush)(TryFindResource("MutedBrush") ?? Brushes.Gray);
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), 1);
        gridPen.Freeze();

        var maxRate = MaxRate();
        DrawPanel(dc, TopMargin, TopHeight, 100, "%", muted, gridPen);
        DrawPanel(dc, BottomTop, BottomHeight, maxRate, "%/h", muted, gridPen);
        DrawTimeAxis(dc, muted, gridPen);

        foreach (var (series, brush) in _series)
        {
            DrawLine(dc, series, brush, TopMargin, TopHeight, 100, p => p.Percent);
            DrawLine(dc, series, brush, BottomTop, BottomHeight, maxRate, p => p.Rate);
        }

        if (!double.IsNaN(_hoverX) && _hoverX >= LeftMargin && _hoverX <= LeftMargin + PlotWidth)
        {
            dc.DrawLine(new Pen(muted, 1), new Point(_hoverX, TopMargin), new Point(_hoverX, BottomTop + BottomHeight));
        }
    }

    private void DrawPanel(DrawingContext dc, double top, double height, double max, string unit, Brush muted, Pen gridPen)
    {
        foreach (var fraction in new[] { 0.0, 0.5, 1.0 })
        {
            var y = top + height - fraction * height;
            dc.DrawLine(gridPen, new Point(LeftMargin, y), new Point(LeftMargin + PlotWidth, y));
            Text(dc, $"{max * fraction:0.#}{(fraction == 1 ? unit : "")}", muted, 10, new Point(2, y - 6));
        }
    }

    private void DrawTimeAxis(DrawingContext dc, Brush muted, Pen gridPen)
    {
        var span = _to - _from;
        var format = span <= TimeSpan.FromHours(48) ? "HH:mm" : span <= TimeSpan.FromDays(60) ? "d MMM" : "MMM yyyy";
        var ticks = Math.Max(2, (int)(PlotWidth / 90));
        for (var i = 0; i <= ticks; i++)
        {
            var t = _from + span * i / ticks;
            var x = XOf(t);
            dc.DrawLine(gridPen, new Point(x, TopMargin), new Point(x, BottomTop + BottomHeight));
            var label = t.LocalDateTime.ToString(format, CultureInfo.CurrentCulture);
            Text(dc, label, muted, 10, new Point(Math.Clamp(x - 18, 0, Math.Max(0, ActualWidth - 44)), BottomTop + BottomHeight + 4));
        }
    }

    private void DrawLine(DrawingContext dc, HistorySeries series, Brush brush, double top, double height, double max, Func<HistoryPoint, double> value)
    {
        var pen = new Pen(brush, 1.8) { LineJoin = PenLineJoin.Round };
        PathFigure? figure = null;
        var figures = new List<PathFigure>();
        Point? lastPoint = null;
        foreach (var p in series.Points)
        {
            var v = value(p);
            if (double.IsNaN(v))
            {
                // Rate is unknown here; the line resumes at the next point that has one.
                figure = null;
                continue;
            }

            var pt = new Point(XOf(p.Time), top + height - Math.Clamp(v / max, 0, 1) * height);
            if (p.Break || figure is null)
            {
                figure = new PathFigure { StartPoint = pt };
                figures.Add(figure);
            }
            else
            {
                figure.Segments.Add(new LineSegment(pt, true));
            }

            lastPoint = pt;
        }

        if (figures.Count > 0)
        {
            dc.DrawGeometry(null, pen, new PathGeometry(figures));
        }

        // A dot marks the newest value; it is also the only mark a single-point segment has.
        if (lastPoint is { } dot)
        {
            dc.DrawEllipse(brush, null, dot, 3, 3);
        }
    }

    private string TipText()
    {
        if (double.IsNaN(_hoverX))
        {
            return "";
        }

        var t = _from + (_to - _from) * ((_hoverX - LeftMargin) / PlotWidth);
        var lines = new List<string> { t.LocalDateTime.ToString("ddd d MMM HH:mm", CultureInfo.CurrentCulture) };
        foreach (var (series, _) in _series)
        {
            // The newest point at or before the hovered time; none means the limit was not recorded yet.
            var p = series.Points.LastOrDefault(x => x.Time <= t);
            if (p is not null && (t - p.Time).Duration() <= TimeSpan.FromMinutes(30))
            {
                lines.Add($"{series.Label}: {p.Percent:0.#}%" + (double.IsNaN(p.Rate) ? "" : $" Â· {p.Rate:0.##}%/h"));
            }
        }

        return string.Join("\n", lines);
    }

    private void Text(DrawingContext dc, string text, Brush brush, double size, Point at)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, at);
    }
}
