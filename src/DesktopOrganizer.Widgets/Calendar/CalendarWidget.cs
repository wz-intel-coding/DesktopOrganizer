using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Settings;

namespace DesktopOrganizer.Widgets.Calendar;

/// <summary>
/// M4.4 桌面日历组件：月视图、当前日期高亮、上 / 下月切换、点击选中日期、星期起始日设置。
/// 仅在月份 / 选中日期 / 跨零点日期变化时重建网格；隐藏时停止零点定时器。
/// </summary>
public sealed class CalendarWidget : DesktopWidgetBase
{
    private static readonly ControlTemplate FlatButtonTemplate = (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
        "<Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' " +
        "BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='4' Padding='{TemplateBinding Padding}'>" +
        "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
        "</Border></ControlTemplate>");

    private static readonly Brush AccentBrush = CreateFrozenBrush(Color.FromRgb(0x4E, 0xA1, 0xFF));
    private static readonly Brush TransparentBrush = Brushes.Transparent;
    private static readonly Brush WhiteBrush = Brushes.White;

    private TextBlock? _headerText;
    private Button? _previousButton;
    private Button? _nextButton;
    private Grid? _weekdayGrid;
    private Grid? _dayGrid;
    private DispatcherTimer? _midnightTimer;
    private int _displayYear;
    private int _displayMonth;
    private DateTime? _selectedDate;
    private Brush _foreground = Brushes.White;

    public CalendarWidget(WidgetInstance instance, IAppLogger? logger = null)
        : base(instance, logger)
    {
    }

    public override string Name => "桌面日历";

    protected override WidgetSettingsBase ParseSettings(string? json) =>
        WidgetSettingsCodec.ParseCalendar(json, Logger);

    protected override FrameworkElement BuildView()
    {
        var now = DateTime.Now;
        _displayYear = now.Year;
        _displayMonth = now.Month;
        _selectedDate = null;

        _previousButton = CreateFlatButton("‹", 0, OnPreviousMonth, 22);
        _nextButton = CreateFlatButton("›", 0, OnNextMonth, 22);
        _headerText = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_previousButton, 0);
        Grid.SetColumn(_headerText, 1);
        Grid.SetColumn(_nextButton, 2);
        headerGrid.Children.Add(_previousButton);
        headerGrid.Children.Add(_headerText);
        headerGrid.Children.Add(_nextButton);

        _weekdayGrid = new Grid { Margin = new Thickness(0, 6, 0, 2) };
        for (int i = 0; i < 7; i++)
        {
            _weekdayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        _dayGrid = new Grid();
        for (int i = 0; i < 7; i++)
        {
            _dayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int i = 0; i < 6; i++)
        {
            _dayGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.Children.Add(headerGrid);
        panel.Children.Add(_weekdayGrid);
        panel.Children.Add(_dayGrid);
        return panel;
    }

    protected override void ApplySettingsCore()
    {
        if (_headerText is null || _weekdayGrid is null || _dayGrid is null)
        {
            return;
        }

        var settings = (CalendarSettings)Settings;
        _foreground = ParseBrush(settings.FontColor, Colors.White);
        _headerText.Foreground = _foreground;
        _headerText.FontSize = Math.Max(12, settings.FontSize + 2);
        if (_previousButton is not null)
        {
            _previousButton.Foreground = _foreground;
            _previousButton.FontSize = Math.Max(14, settings.FontSize + 4);
        }

        if (_nextButton is not null)
        {
            _nextButton.Foreground = _foreground;
            _nextButton.FontSize = Math.Max(14, settings.FontSize + 4);
        }

        RenderMonth();
    }

    protected override void OnShown()
    {
        // 隐藏期间可能已跨零点 / 跨月：显示时先刷新一次，再启动到下一个零点的定时器
        RenderMonth();
        _midnightTimer ??= CreateMidnightTimer();
        _midnightTimer.Stop();
        ScheduleMidnightTimer();
        _midnightTimer.Start();
    }

    protected override void OnHidden()
    {
        _midnightTimer?.Stop();
    }

    protected override void OnDisposed()
    {
        if (_midnightTimer is not null)
        {
            _midnightTimer.Stop();
            _midnightTimer.Tick -= OnMidnightTick;
            _midnightTimer = null;
        }
    }

    private DispatcherTimer CreateMidnightTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        timer.Tick += OnMidnightTick;
        return timer;
    }

    private void ScheduleMidnightTimer()
    {
        if (_midnightTimer is null)
        {
            return;
        }

        var now = DateTime.Now;
        var nextMidnight = now.Date.AddDays(1);
        var interval = nextMidnight - now;
        _midnightTimer.Interval = interval > TimeSpan.FromSeconds(1) ? interval : TimeSpan.FromSeconds(1);
    }

    private void OnMidnightTick(object? sender, EventArgs e)
    {
        // 跨零点：当前日期高亮需更新
        RenderMonth();
        ScheduleMidnightTimer();
    }

    private void OnPreviousMonth(object? sender, RoutedEventArgs e)
    {
        var (year, month) = CalendarGridBuilder.GetPreviousMonth(_displayYear, _displayMonth);
        _displayYear = year;
        _displayMonth = month;
        RenderMonth();
    }

    private void OnNextMonth(object? sender, RoutedEventArgs e)
    {
        var (year, month) = CalendarGridBuilder.GetNextMonth(_displayYear, _displayMonth);
        _displayYear = year;
        _displayMonth = month;
        RenderMonth();
    }

    private void OnDayClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DateTime date })
        {
            _selectedDate = date;
            RenderMonth();
        }
    }

    private void RenderMonth()
    {
        if (_headerText is null || _weekdayGrid is null || _dayGrid is null || Settings is null)
        {
            return;
        }

        var settings = (CalendarSettings)Settings;
        _headerText.Text = $"{_displayYear} 年 {_displayMonth} 月";

        var headers = CalendarGridBuilder.GetWeekdayHeaders(settings.WeekStartDay);
        _weekdayGrid.Children.Clear();
        for (int i = 0; i < headers.Count; i++)
        {
            var label = new TextBlock
            {
                Text = headers[i],
                Foreground = _foreground,
                FontSize = Math.Max(10, settings.FontSize - 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, i);
            _weekdayGrid.Children.Add(label);
        }

        _dayGrid.Children.Clear();
        var cells = CalendarGridBuilder.BuildMonth(
            _displayYear,
            _displayMonth,
            settings.WeekStartDay,
            DateTime.Today,
            _selectedDate);
        for (int index = 0; index < cells.Count; index++)
        {
            var cell = cells[index];
            if (cell.Date is null)
            {
                continue;
            }

            var date = cell.Date.Value;
            var button = new Button
            {
                Content = date.Day.ToString(CultureInfo.InvariantCulture),
                Tag = date,
                Template = FlatButtonTemplate,
                Margin = new Thickness(1),
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 20,
                FontSize = settings.FontSize,
                Foreground = _foreground,
                Background = TransparentBrush,
                BorderBrush = TransparentBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null
            };
            if (cell.IsSelected)
            {
                button.Background = AccentBrush;
                button.BorderBrush = AccentBrush;
                button.Foreground = WhiteBrush;
                button.FontWeight = FontWeights.Bold;
            }
            else if (cell.IsToday)
            {
                button.BorderBrush = AccentBrush;
                button.FontWeight = FontWeights.Bold;
            }

            button.Click += OnDayClick;
            Grid.SetRow(button, index / 7);
            Grid.SetColumn(button, index % 7);
            _dayGrid.Children.Add(button);
        }
    }

    private static Button CreateFlatButton(string content, double tag, RoutedEventHandler clickHandler, double minWidth)
    {
        var button = new Button
        {
            Content = content,
            Template = FlatButtonTemplate,
            Background = TransparentBrush,
            BorderBrush = TransparentBrush,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 0, 6, 0),
            MinWidth = minWidth,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        button.Click += clickHandler;
        return button;
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>桌面日历工厂。</summary>
public sealed class CalendarWidgetFactory : IWidgetFactory
{
    private readonly IAppLogger? _logger;

    public CalendarWidgetFactory(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public WidgetType WidgetType => WidgetType.Calendar;

    public IDesktopWidget Create(WidgetInstance instance) => new CalendarWidget(instance, _logger);
}
