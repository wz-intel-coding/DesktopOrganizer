using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Settings;

namespace DesktopOrganizer.Widgets.Clock;

/// <summary>M4.3 模拟时钟组件：传统表盘（时针 / 分针 / 秒针 / 刻度），可选日期 / 星期，每秒刷新一次，隐藏时停止。</summary>
public sealed class AnalogClockWidget : DesktopWidgetBase
{
    private AnalogClockFace? _face;
    private TextBlock? _subText;
    private DispatcherTimer? _timer;

    public AnalogClockWidget(WidgetInstance instance, IAppLogger? logger = null)
        : base(instance, logger)
    {
    }

    public override string Name => "模拟时钟";

    protected override WidgetSettingsBase ParseSettings(string? json) =>
        WidgetSettingsCodec.ParseAnalogClock(json, Logger);

    protected override FrameworkElement BuildView()
    {
        _face = new AnalogClockFace { Margin = new Thickness(2) };
        _subText = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
            Margin = new Thickness(0, 4, 0, 0)
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_face, 0);
        Grid.SetRow(_subText, 1);
        grid.Children.Add(_face);
        grid.Children.Add(_subText);
        return grid;
    }

    protected override void ApplySettingsCore()
    {
        if (_face is null || _subText is null)
        {
            return;
        }

        var settings = (AnalogClockSettings)Settings;
        var brush = ParseBrush(settings.FontColor, Colors.White);
        _face.ForeColor = brush.Color;
        _face.InvalidateVisual();
        _subText.Foreground = brush;
        _subText.FontSize = settings.FontSize;
        UpdateClock();
    }

    protected override void OnShown()
    {
        UpdateClock();
        _timer ??= CreateTimer();
        _timer.Stop();
        var now = DateTime.Now;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, 1000 - now.Millisecond));
        _timer.Start();
    }

    protected override void OnHidden()
    {
        _timer?.Stop();
    }

    protected override void OnDisposed()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            _timer = null;
        }
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        timer.Tick += OnTimerTick;
        return timer;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_timer is not null)
        {
            _timer.Interval = TimeSpan.FromSeconds(1);
        }

        UpdateClock();
    }

    private void UpdateClock()
    {
        if (_face is null || _subText is null || Settings is null)
        {
            return;
        }

        var now = DateTime.Now;
        _face.Time = now;
        _face.InvalidateVisual();
        var settings = (AnalogClockSettings)Settings;
        var subLine = ClockFormatter.FormatSubLine(now, settings.ShowDate, settings.ShowWeekday);
        _subText.Text = subLine;
        _subText.Visibility = string.IsNullOrEmpty(subLine) ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// <summary>模拟时钟表盘绘制逻辑（OnRender，无逐帧动画，由外部每秒 InvalidateVisual 触发）。</summary>
public sealed class AnalogClockFace : FrameworkElement
{
    private static readonly Brush SecondHandBrush = CreateFrozenBrush(Color.FromRgb(0xF8, 0x71, 0x71));

    public DateTime Time { get; set; } = DateTime.Now;

    public Color ForeColor { get; set; } = Colors.White;

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 4)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = size / 2 - 4;
        if (radius <= 2)
        {
            return;
        }

        var brush = CreateFrozenBrush(ForeColor);
        var ringPen = CreatePen(brush, Math.Max(1.5, size * 0.014));
        drawingContext.DrawEllipse(null, ringPen, center, radius, radius);

        // 60 个刻度：整点刻度更长更粗
        for (int i = 0; i < 60; i++)
        {
            var angle = i * 6 * Math.PI / 180.0;
            var isHour = i % 5 == 0;
            var inner = radius - radius * (isHour ? 0.14 : 0.07);
            var outer = radius - radius * 0.03;
            var start = new Point(center.X + Math.Sin(angle) * inner, center.Y - Math.Cos(angle) * inner);
            var end = new Point(center.X + Math.Sin(angle) * outer, center.Y - Math.Cos(angle) * outer);
            var pen = CreatePen(brush, isHour ? Math.Max(1.5, size * 0.018) : Math.Max(1.0, size * 0.008));
            drawingContext.DrawLine(pen, start, end);
        }

        var (hourDegrees, minuteDegrees, secondDegrees) = ClockFormatter.GetAnalogAngles(Time);
        DrawHand(drawingContext, center, radius * 0.50, hourDegrees, Math.Max(2, size * 0.032), brush);
        DrawHand(drawingContext, center, radius * 0.72, minuteDegrees, Math.Max(1.5, size * 0.022), brush);
        DrawHand(drawingContext, center, radius * 0.82, secondDegrees, Math.Max(1, size * 0.010), SecondHandBrush);

        var dot = Math.Max(2, size * 0.022);
        drawingContext.DrawEllipse(brush, null, center, dot, dot);
    }

    private static void DrawHand(
        DrawingContext drawingContext,
        Point center,
        double length,
        double degrees,
        double thickness,
        Brush brush)
    {
        var radians = degrees * Math.PI / 180.0;
        var end = new Point(center.X + Math.Sin(radians) * length, center.Y - Math.Cos(radians) * length);
        drawingContext.DrawLine(CreatePen(brush, thickness), center, end);
    }

    private static Pen CreatePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>模拟时钟工厂。</summary>
public sealed class AnalogClockWidgetFactory : IWidgetFactory
{
    private readonly IAppLogger? _logger;

    public AnalogClockWidgetFactory(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public WidgetType WidgetType => WidgetType.AnalogClock;

    public IDesktopWidget Create(WidgetInstance instance) => new AnalogClockWidget(instance, _logger);
}
