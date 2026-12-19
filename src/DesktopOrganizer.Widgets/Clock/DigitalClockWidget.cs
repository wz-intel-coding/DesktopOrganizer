using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Settings;

namespace DesktopOrganizer.Widgets.Clock;

/// <summary>M4.2 数字时钟组件：时间、日期、星期（可分别隐藏），12 / 24 小时制，对齐整秒的 1 秒定时器，隐藏时停止。</summary>
public sealed class DigitalClockWidget : DesktopWidgetBase
{
    private TextBlock? _timeText;
    private TextBlock? _subText;
    private DispatcherTimer? _timer;
    private int _lastSecondKey = -1;
    private string? _lastSubLine;

    public DigitalClockWidget(WidgetInstance instance, IAppLogger? logger = null)
        : base(instance, logger)
    {
    }

    public override string Name => "数字时钟";

    protected override WidgetSettingsBase ParseSettings(string? json) =>
        WidgetSettingsCodec.ParseDigitalClock(json, Logger);

    protected override FrameworkElement BuildView()
    {
        _timeText = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
            FontWeight = FontWeights.SemiBold
        };
        _subText = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(_timeText);
        panel.Children.Add(_subText);
        return panel;
    }

    protected override void ApplySettingsCore()
    {
        if (_timeText is null || _subText is null)
        {
            return;
        }

        var settings = (DigitalClockSettings)Settings;
        var brush = ParseBrush(settings.FontColor, Colors.White);
        _timeText.Foreground = brush;
        _timeText.FontSize = settings.FontSize;
        _subText.Foreground = brush;
        _subText.FontSize = Math.Max(10, Math.Round(settings.FontSize * 0.28));
        _lastSubLine = null;
        UpdateClock(force: true);
    }

    protected override void OnShown()
    {
        UpdateClock(force: true);
        _timer ??= CreateTimer();
        _timer.Stop();
        // 对齐到下一个整秒触发，之后每秒一次
        var now = DateTime.Now;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, 1000 - now.Millisecond));
        _timer.Start();
    }

    protected override void OnHidden()
    {
        _timer?.Stop();
        _lastSecondKey = -1;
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

        UpdateClock(force: false);
    }

    private void UpdateClock(bool force)
    {
        if (_timeText is null || _subText is null || Settings is null)
        {
            return;
        }

        var now = DateTime.Now;
        var key = now.Hour * 3600 + now.Minute * 60 + now.Second;
        if (!force && key == _lastSecondKey)
        {
            return;
        }

        _lastSecondKey = key;
        var settings = (DigitalClockSettings)Settings;
        _timeText.Text = ClockFormatter.FormatTime(now, settings.Use24Hour);
        // 日期 / 星期行每天只变化一次：仅内容变化时才更新文本与可见性，避免每秒触发无意义布局
        var subLine = ClockFormatter.FormatSubLine(now, settings.ShowDate, settings.ShowWeekday);
        if (force || !string.Equals(_lastSubLine, subLine, StringComparison.Ordinal))
        {
            _lastSubLine = subLine;
            _subText.Text = subLine;
            _subText.Visibility = string.IsNullOrEmpty(subLine) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}

/// <summary>数字时钟工厂。</summary>
public sealed class DigitalClockWidgetFactory : IWidgetFactory
{
    private readonly IAppLogger? _logger;

    public DigitalClockWidgetFactory(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public WidgetType WidgetType => WidgetType.DigitalClock;

    public IDesktopWidget Create(WidgetInstance instance) => new DigitalClockWidget(instance, _logger);
}
