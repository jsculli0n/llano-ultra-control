using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using Llano.Core;

namespace Llano.App;

public sealed class CoolingHistoryChart : FrameworkElement
{
    private static readonly Pen RpmLine = Line(Color.FromRgb(91, 222, 189));
    private static readonly Pen CpuLine = Line(Color.FromRgb(255, 176, 106));
    private static readonly Pen GpuLine = Line(Color.FromRgb(132, 169, 255));
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(24);
    private static readonly Typeface LabelFace = new("Segoe UI");
    private readonly List<CoolingSample> samples = [];
    private readonly List<ChartPoint> run = [];
    private DateTimeOffset end = DateTimeOffset.UtcNow;
    private TimeSpan range = TimeSpan.FromMinutes(5);
    private Point? pointer;
    private DateTimeOffset? selectedTime;
    private static readonly DependencyPropertyKey KeyboardReadingKey = DependencyProperty.RegisterReadOnly(
        nameof(KeyboardReading), typeof(string), typeof(CoolingHistoryChart), new PropertyMetadata(""));
    public static readonly DependencyProperty KeyboardReadingProperty = KeyboardReadingKey.DependencyProperty;
    public string KeyboardReading => (string)GetValue(KeyboardReadingProperty);
    private readonly System.Windows.Controls.ToolTip readingTip = new();
    private DrawingGroup? chart;
    private Rect chartBounds;
    private Pen? chartGrid;

    private Rect Plot => new(43, 12, Math.Max(1, ActualWidth - 82), Math.Max(1, ActualHeight - 38));

    public CoolingHistoryChart() => ToolTip = readingTip;

    public void Show(CoolingHistory history, DateTimeOffset now, TimeSpan window)
    {
        history.CopyViewTo(samples, now, window);
        end = now;
        range = window;
        chart = null;
        if (IsKeyboardFocused) UpdateKeyboardReading();
        UpdateReadingTip();
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        selectedTime = null;
        UpdateKeyboardReading();
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        SetValue(KeyboardReadingKey, "");
        selectedTime = null;
        InvalidateVisual();
    }

    private int SelectedIndex => selectedTime is { } time
        ? CoolingHistory.NearestIndex(CollectionsMarshal.AsSpan(samples), time) : samples.Count - 1;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || samples.Count == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Home: selectedTime = samples[0].At; break;
            case Key.End: selectedTime = null; break;
            case Key.Left: selectedTime = samples[Math.Max(0, SelectedIndex - 1)].At; break;
            case Key.Right: selectedTime = samples[Math.Min(samples.Count - 1, SelectedIndex + 1)].At; break;
            default: return;
        }
        e.Handled = true;
        UpdateKeyboardReading();
        InvalidateVisual();
    }

    private void UpdateKeyboardReading()
    {
        int index = SelectedIndex;
        string text = index >= 0 ? Describe(samples[index]) : "No readings in this time range.";
        SetValue(KeyboardReadingKey, text);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        pointer = e.GetPosition(this);
        UpdateReadingTip();
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        pointer = null;
        InvalidateVisual();
    }

    private void UpdateReadingTip()
    {
        if (pointer is not { } cursor || !Plot.Contains(cursor) || samples.Count == 0)
        {
            readingTip.Content = "Hover over the chart to inspect a reading.";
            return;
        }
        var area = Plot;
        var time = end - range + range * ((cursor.X - area.Left) / area.Width);
        if (CoolingHistory.Nearest(CollectionsMarshal.AsSpan(samples), time) is not { } sample || (sample.At - time).Duration() > Gap)
        {
            readingTip.Content = $"{time.LocalDateTime:g} · No data";
            return;
        }
        readingTip.Content = Describe(sample);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var area = Plot;
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var grid = TelemetryInk.Get<Pen>("ChartGridPen");
        if (chart is null || chartBounds != area || chartGrid != grid)
        {
            chart = new();
            chartBounds = area;
            chartGrid = grid;
            using (var layer = chart.Open()) DrawChart(layer, area, grid);
            chart.Freeze();
        }
        drawing.DrawDrawing(chart);
        if (IsKeyboardFocused && samples.Count > 0)
        {
            double x = area.Right - area.Width * ((end - samples[SelectedIndex].At) / range);
            drawing.DrawLine(TelemetryInk.Get<Pen>("ChartLinePen"), new(x, area.Top), new(x, area.Bottom));
        }
        if (pointer is { } cursor && area.Contains(cursor))
            drawing.DrawLine(grid, new(cursor.X, area.Top), new(cursor.X, area.Bottom));
    }

    private void DrawChart(DrawingContext drawing, Rect area, Pen grid)
    {
        for (int i = 0; i <= 4; i++)
        {
            double y = area.Bottom - area.Height * i / 4;
            drawing.DrawLine(grid, new(area.Left, y), new(area.Right, y));
            Label(drawing, (i * 700).ToString("N0"), new(1, y - 7), RpmLine.Brush);
            Label(drawing, $"{i * 30}°", new(area.Right + 7, y - 7), TelemetryInk.Label);
        }
        for (int i = 0; i <= 4; i++)
        {
            double x = area.Left + area.Width * i / 4;
            drawing.DrawLine(grid, new(x, area.Top), new(x, area.Bottom));
            var time = (end - range * (1 - i / 4.0)).LocalDateTime;
            string label = i == 4 ? "Now" : time.ToString(range <= TimeSpan.FromMinutes(5) ? "HH:mm:ss" : "HH:mm");
            Label(drawing, label, new(x - (i == 0 ? 0 : i == 4 ? 24 : 22), area.Bottom + 7), TelemetryInk.Label);
        }

        drawing.PushClip(new RectangleGeometry(area));
        DrawSeries(RpmLine, sample => sample.Rpm, V12UltraStatus.SpeedRange.Maximum);
        DrawSeries(CpuLine, sample => sample.Cpu, 120);
        DrawSeries(GpuLine, sample => sample.Gpu, 120);
        drawing.Pop();

        if (!samples.Any(sample => sample.Rpm.HasValue || sample.Cpu.HasValue || sample.Gpu.HasValue))
            Label(drawing, "Waiting for cooler or temperature readings", new(area.Left + 10, area.Top + 10), TelemetryInk.Label);

        void DrawSeries(Pen pen, Func<CoolingSample, float?> value, int maximum)
        {
            var path = new StreamGeometry();
            using (var segment = path.Open())
            {
                run.Clear();
                CoolingSample? previous = null;
                foreach (var sample in samples)
                {
                    if (value(sample) is not { } data) { previous = null; continue; }
                    double age = (end - sample.At).TotalSeconds;
                    var point = new Point(area.Right - area.Width * age / range.TotalSeconds,
                        area.Bottom - Math.Clamp(data / maximum, 0, 1) * area.Height);
                    if (previous is not { } prior || sample.At - prior.At > Gap)
                    {
                        AddRun(segment);
                        drawing.DrawEllipse(pen.Brush, null, point, 1.6, 1.6);
                    }
                    run.Add(new(point.X, point.Y));
                    previous = sample;
                }
                AddRun(segment);
            }
            path.Freeze();
            drawing.DrawGeometry(null, pen, path);
        }

        void AddRun(StreamGeometryContext segment)
        {
            if (run.Count == 0) return;
            // A day holds many samples per pixel. Draw only the ones that change the line.
            var points = CollectionsMarshal.AsSpan(run);
            points = points[..ChartReduction.Reduce(points, columnWidth: 1)];
            segment.BeginFigure(new(points[0].X, points[0].Y), false, false);
            foreach (var point in points[1..]) segment.LineTo(new(point.X, point.Y), true, false);
            run.Clear();
        }
    }

    private void Label(DrawingContext drawing, string text, Point at, Brush brush) =>
        drawing.DrawText(new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            LabelFace, 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), at);

    private static string Format(float? number, string unit) => number is { } value ? $"{value:0.#} {unit}" : "—";

    private static string Describe(CoolingSample sample) =>
        $"{sample.At.LocalDateTime:G}   Cooler {Format(sample.Rpm, "RPM")}   CPU {Format(sample.Cpu, "°C")}   GPU {Format(sample.Gpu, "°C")}";

    private static Pen Line(Color color)
    {
        var pen = new Pen(new SolidColorBrush(color), 1.65);
        pen.Freeze();
        return pen;
    }
}
