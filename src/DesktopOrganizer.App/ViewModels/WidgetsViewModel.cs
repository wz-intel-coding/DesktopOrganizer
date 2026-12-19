using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Management;
using DesktopOrganizer.Widgets.Settings;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>「小组件」页 ViewModel（M4.5）：添加数字时钟 / 模拟时钟 / 桌面日历，编辑设置与显隐 / 锁定 / 删除。</summary>
public partial class WidgetsViewModel : ObservableObject
{
    private readonly WidgetManager _widgetManager;
    private readonly IMonitorService _monitorService;

    public string Title => "小组件";

    public string Description => "数字时钟、模拟时钟与桌面日历：添加、显示 / 隐藏、锁定与外观设置。";

    public ObservableCollection<WidgetRowViewModel> Widgets { get; } = new();

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isEmpty = true;

    public WidgetsViewModel(WidgetManager widgetManager, IMonitorService monitorService)
    {
        _widgetManager = widgetManager ?? throw new ArgumentNullException(nameof(widgetManager));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _widgetManager.WidgetsChanged += OnWidgetsChanged;
    }

    public async Task RefreshAsync()
    {
        try
        {
            var widgets = await _widgetManager.GetWidgetsAsync();
            Widgets.Clear();
            foreach (var widget in widgets)
            {
                Widgets.Add(new WidgetRowViewModel(widget, _widgetManager));
            }

            IsEmpty = Widgets.Count == 0;
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载小组件失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private Task AddDigitalClockAsync() => AddAsync(WidgetType.DigitalClock);

    [RelayCommand]
    private Task AddAnalogClockAsync() => AddAsync(WidgetType.AnalogClock);

    [RelayCommand]
    private Task AddCalendarAsync() => AddAsync(WidgetType.Calendar);

    private async Task AddAsync(WidgetType widgetType)
    {
        try
        {
            var monitor = _monitorService.GetPrimaryMonitor();
            await _widgetManager.AddAsync(widgetType, monitor.MonitorId);
            await RefreshAsync();
            StatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            StatusMessage = $"添加小组件失败：{ex.Message}";
        }
    }

    private void OnWidgetsChanged(object? sender, EventArgs e) => _ = RefreshAsync();
}

/// <summary>小组件列表行 ViewModel：显示状态、操作与按组件类型编辑设置。</summary>
public partial class WidgetRowViewModel : ObservableObject
{
    private static readonly Regex ColorRegex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private readonly WidgetInstance _instance;
    private readonly WidgetManager _manager;

    public IReadOnlyList<string> WeekStartOptions { get; } = ["周日", "周一"];

    public WidgetRowViewModel(WidgetInstance instance, WidgetManager manager)
    {
        _instance = instance ?? throw new ArgumentNullException(nameof(instance));
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));

        _isVisible = instance.IsVisible;
        _isLocked = instance.IsLocked;
        var settings = WidgetSettingsCodec.Parse(instance.WidgetType, instance.SettingsJson);
        _fontSizeText = settings.FontSize.ToString(CultureInfo.InvariantCulture);
        _fontColor = settings.FontColor;
        _backgroundOpacityText = settings.BackgroundOpacity.ToString(CultureInfo.InvariantCulture);
        switch (settings)
        {
            case DigitalClockSettings digital:
                _use24Hour = digital.Use24Hour;
                _showDate = digital.ShowDate;
                _showWeekday = digital.ShowWeekday;
                _weekStartOption = WeekStartOptions[1];
                break;
            case AnalogClockSettings analog:
                _showDate = analog.ShowDate;
                _showWeekday = analog.ShowWeekday;
                _weekStartOption = WeekStartOptions[1];
                break;
            case CalendarSettings calendar:
                _weekStartOption = calendar.WeekStartDay == WeekStartDay.Sunday
                    ? WeekStartOptions[0]
                    : WeekStartOptions[1];
                break;
        }
    }

    public string Id => _instance.Id;

    public string Name => _instance.WidgetType switch
    {
        WidgetType.DigitalClock => "数字时钟",
        WidgetType.AnalogClock => "模拟时钟",
        _ => "桌面日历"
    };

    public bool IsDigitalClock => _instance.WidgetType == WidgetType.DigitalClock;

    public bool IsAnalogClock => _instance.WidgetType == WidgetType.AnalogClock;

    public bool IsCalendar => _instance.WidgetType == WidgetType.Calendar;

    public bool ShowsDateOptions => IsDigitalClock || IsAnalogClock;

    public bool ShowsWeekStartOption => IsCalendar;

    public string PositionText => $"位置 ({_instance.X}, {_instance.Y}) · 尺寸 {_instance.Width} × {_instance.Height}";

    public string StateText => $"{(IsVisible ? "显示中" : "已隐藏")} · {(IsLocked ? "已锁定" : "未锁定")}";

    public string VisibilityActionText => IsVisible ? "隐藏" : "显示";

    public string LockActionText => IsLocked ? "解锁" : "锁定";

    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private bool _use24Hour;

    [ObservableProperty]
    private bool _showDate;

    [ObservableProperty]
    private bool _showWeekday;

    [ObservableProperty]
    private string _weekStartOption = "周一";

    [ObservableProperty]
    private string _fontSizeText = "14";

    [ObservableProperty]
    private string _fontColor = "#FFFFFF";

    [ObservableProperty]
    private string _backgroundOpacityText = "0.35";

    [ObservableProperty]
    private string _notice = string.Empty;

    partial void OnIsVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(VisibilityActionText));
    }

    partial void OnIsLockedChanged(bool value)
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(LockActionText));
    }

    [RelayCommand]
    private async Task ToggleVisibleAsync()
    {
        try
        {
            await _manager.SetVisibleAsync(Id, !IsVisible);
            IsVisible = !IsVisible;
            Notice = string.Empty;
        }
        catch (Exception ex)
        {
            Notice = $"切换显示状态失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ToggleLockedAsync()
    {
        try
        {
            await _manager.SetLockedAsync(Id, !IsLocked);
            IsLocked = !IsLocked;
            Notice = string.Empty;
        }
        catch (Exception ex)
        {
            Notice = $"切换锁定状态失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        try
        {
            await _manager.RemoveAsync(Id);
        }
        catch (Exception ex)
        {
            Notice = $"删除小组件失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ApplySettingsAsync()
    {
        if (!double.TryParse(FontSizeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var fontSize) ||
            fontSize < 8 || fontSize > 256)
        {
            Notice = "字体大小需为 8–256 的数字。";
            return;
        }

        if (!double.TryParse(BackgroundOpacityText, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity) ||
            opacity < 0 || opacity > 1)
        {
            Notice = "背景透明度需为 0–1 的数字。";
            return;
        }

        var fontColor = FontColor.Trim();
        if (!ColorRegex.IsMatch(fontColor))
        {
            Notice = "字体颜色需为 #RRGGBB 格式。";
            return;
        }

        WidgetSettingsBase settings = _instance.WidgetType switch
        {
            WidgetType.DigitalClock => new DigitalClockSettings
            {
                Use24Hour = Use24Hour,
                ShowDate = ShowDate,
                ShowWeekday = ShowWeekday,
                FontSize = fontSize,
                FontColor = fontColor,
                BackgroundOpacity = opacity
            },
            WidgetType.AnalogClock => new AnalogClockSettings
            {
                ShowDate = ShowDate,
                ShowWeekday = ShowWeekday,
                FontSize = fontSize,
                FontColor = fontColor,
                BackgroundOpacity = opacity
            },
            _ => new CalendarSettings
            {
                WeekStartDay = string.Equals(WeekStartOption, "周日", StringComparison.Ordinal)
                    ? WeekStartDay.Sunday
                    : WeekStartDay.Monday,
                FontSize = fontSize,
                FontColor = fontColor,
                BackgroundOpacity = opacity
            }
        };

        try
        {
            await _manager.UpdateSettingsAsync(Id, settings);
            Notice = "已应用并保存。";
        }
        catch (Exception ex)
        {
            Notice = $"保存设置失败：{ex.Message}";
        }
    }
}
