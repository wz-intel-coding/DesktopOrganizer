using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Desktop.DesktopItems;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>
/// 「外观设置」页 ViewModel（M3.4）：主题选择（深色 / 浅色 / 跟随系统）+ 分组标题栏颜色设置（即时生效并保存）。
/// 按 D-11：V1 不提供分组透明度控件。
/// </summary>
public partial class AppearanceViewModel : ObservableObject
{
    private static readonly IReadOnlyList<string> PresetColors =
    [
        "#1F2A37", "#2D3B4E", "#3B2F4A", "#1E3A34",
        "#3A2E2E", "#2B4A63", "#4A3B22", "#5A3A4A",
        "#FFFFFF", "#F2F6FB", "#E8F0FB", "#FDECEC",
        "#EAF6EE", "#FFF6DF", "#F1ECFB", "#E6F5F7"
    ];

    private readonly IDesktopGroupService _groupService;
    private readonly IAppSettingsService _settingsService;
    private readonly DesktopLayoutCoordinator _coordinator;
    private readonly Action<AppTheme> _applyTheme;

    public string Title => "外观设置";

    public string Description => "主题与分组标题栏颜色设置。";

    public ObservableCollection<AppearanceGroupRowViewModel> Groups { get; } = new();

    [ObservableProperty]
    private AppTheme _selectedTheme = AppTheme.Dark;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public bool IsDarkSelected => SelectedTheme == AppTheme.Dark;

    public bool IsLightSelected => SelectedTheme == AppTheme.Light;

    public bool IsSystemSelected => SelectedTheme == AppTheme.System;

    public string ThemeNote => SelectedTheme switch
    {
        AppTheme.Dark => "深色技术感主题（默认）。",
        AppTheme.Light => "浅色主题：浅色背景与深色文字。",
        AppTheme.System => "跟随 Windows「应用模式」设置（浅色 / 深色）。",
        _ => string.Empty
    };

    public string TransparencyNote =>
        "说明：V1 不提供分组透明度控件（方案 A′ 下桌面层无法呈现半透明分组背景）；小组件背景透明度将在 M4 由组件宿主承载。";

    public AppearanceViewModel(
        IDesktopGroupService groupService,
        IAppSettingsService settingsService,
        DesktopLayoutCoordinator coordinator,
        Action<AppTheme> applyTheme)
    {
        _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _applyTheme = applyTheme ?? throw new ArgumentNullException(nameof(applyTheme));
    }

    partial void OnSelectedThemeChanged(AppTheme value)
    {
        OnPropertyChanged(nameof(IsDarkSelected));
        OnPropertyChanged(nameof(IsLightSelected));
        OnPropertyChanged(nameof(IsSystemSelected));
        OnPropertyChanged(nameof(ThemeNote));
    }

    /// <summary>重新加载当前主题与分组颜色列表。</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var preferences = await _settingsService.LoadAsync();
            SelectedTheme = preferences.Theme;
            var groups = await _groupService.GetGroupsAsync();
            Groups.Clear();
            foreach (var group in groups)
            {
                Groups.Add(new AppearanceGroupRowViewModel(group, PresetColors, ApplyColorAsync));
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载外观设置失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SelectThemeAsync(string? target)
    {
        if (!Enum.TryParse<AppTheme>(target, ignoreCase: true, out var theme))
        {
            return;
        }

        try
        {
            var preferences = await _settingsService.LoadAsync();
            preferences.Theme = theme;
            await _settingsService.SaveAsync(preferences);
            _applyTheme(theme);
            SelectedTheme = theme;
            StatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            StatusMessage = $"切换主题失败：{ex.Message}";
        }
    }

    private async Task ApplyColorAsync(string groupId, string hex)
    {
        try
        {
            await _coordinator.SetAppearanceAsync(groupId, hex);
            await RefreshAsync();
            StatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存分组颜色失败：{ex.Message}";
        }
    }
}

/// <summary>外观设置页的分组颜色行视图模型。</summary>
public sealed class AppearanceGroupRowViewModel
{
    public AppearanceGroupRowViewModel(
        DesktopGroup group,
        IReadOnlyList<string> presetColors,
        Func<string, string, Task> applyColor)
    {
        GroupId = group.Id;
        Name = group.Name;
        BackgroundColor = group.BackgroundColor;
        BackgroundBrush = CreateBrush(group.BackgroundColor);
        var options = new List<GroupColorOptionViewModel>(presetColors.Count);
        foreach (var hex in presetColors)
        {
            var color = hex;
            options.Add(new GroupColorOptionViewModel(
                color,
                CreateBrush(color),
                new AsyncRelayCommand(() => applyColor(GroupId, color))));
        }

        ColorOptions = options;
    }

    public string GroupId { get; }

    public string Name { get; }

    public string BackgroundColor { get; }

    public Brush BackgroundBrush { get; }

    public IReadOnlyList<GroupColorOptionViewModel> ColorOptions { get; }

    private static Brush CreateBrush(string? hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var value = hex.StartsWith('#') ? hex : "#" + hex;
                var color = (Color)ColorConverter.ConvertFromString(value);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }
        catch (Exception)
        {
            // 非法颜色回退默认色
        }

        var fallback = new SolidColorBrush(Color.FromRgb(0x1F, 0x2A, 0x37));
        fallback.Freeze();
        return fallback;
    }
}

/// <summary>外观设置页的颜色色块选项。</summary>
public sealed class GroupColorOptionViewModel
{
    public GroupColorOptionViewModel(string hex, Brush brush, IAsyncRelayCommand applyCommand)
    {
        Hex = hex;
        Brush = brush;
        ApplyCommand = applyCommand;
    }

    public string Hex { get; }

    public Brush Brush { get; }

    public IAsyncRelayCommand ApplyCommand { get; }
}
