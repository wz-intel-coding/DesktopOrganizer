using System.Windows;
using System.Windows.Media;
using DesktopOrganizer.Core.Models;
using Microsoft.Win32;

namespace DesktopOrganizer.App.Services;

/// <summary>M3.4 应用主题管理：解析深色 / 浅色 / 跟随系统并替换应用资源画刷，通知界面与桌面面板刷新。</summary>
public sealed class AppThemeManager
{
    private static readonly IReadOnlyDictionary<string, string> DarkPalette = new Dictionary<string, string>
    {
        ["WindowBackgroundBrush"] = "#0F141B",
        ["NavigationBackgroundBrush"] = "#141A23",
        ["CardBackgroundBrush"] = "#18202B",
        ["CardBorderBrush"] = "#263140",
        ["DividerBrush"] = "#232E3D",
        ["TextPrimaryBrush"] = "#E8EEF6",
        ["TextSecondaryBrush"] = "#A2B0C2",
        ["TextMutedBrush"] = "#728095",
        ["AccentBrush"] = "#4EA1FF",
        ["AccentSoftBrush"] = "#1B3149",
        ["HoverBackgroundBrush"] = "#1C2533",
        ["ButtonBackgroundBrush"] = "#243244",
        ["ButtonHoverBackgroundBrush"] = "#2D3E54",
        ["ButtonPressedBackgroundBrush"] = "#1F2B3B",
        ["ErrorTextBrush"] = "#F87171"
    };

    private static readonly IReadOnlyDictionary<string, string> LightPalette = new Dictionary<string, string>
    {
        ["WindowBackgroundBrush"] = "#F3F6FA",
        ["NavigationBackgroundBrush"] = "#E9EEF5",
        ["CardBackgroundBrush"] = "#FFFFFF",
        ["CardBorderBrush"] = "#D3DDE9",
        ["DividerBrush"] = "#E1E8F1",
        ["TextPrimaryBrush"] = "#18222F",
        ["TextSecondaryBrush"] = "#44556A",
        ["TextMutedBrush"] = "#72839A",
        ["AccentBrush"] = "#2563EB",
        ["AccentSoftBrush"] = "#DCE8FC",
        ["HoverBackgroundBrush"] = "#E5ECF6",
        ["ButtonBackgroundBrush"] = "#E7EDF6",
        ["ButtonHoverBackgroundBrush"] = "#D9E3F0",
        ["ButtonPressedBackgroundBrush"] = "#CBD7E8",
        ["ErrorTextBrush"] = "#DC2626"
    };

    public event EventHandler? ThemeChanged;

    /// <summary>用户选择的主题（含「跟随系统」）。</summary>
    public AppTheme SelectedTheme { get; private set; } = AppTheme.Dark;

    /// <summary>当前实际生效的主题（解析「跟随系统」后恒为 Dark 或 Light）。</summary>
    public AppTheme EffectiveTheme { get; private set; } = AppTheme.Dark;

    public bool IsLightEffective => EffectiveTheme == AppTheme.Light;

    public void Apply(AppTheme theme)
    {
        SelectedTheme = theme;
        EffectiveTheme = theme == AppTheme.System
            ? (IsSystemLightTheme() ? AppTheme.Light : AppTheme.Dark)
            : theme;
        ApplyPalette(IsLightEffective ? LightPalette : DarkPalette);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void ApplyPalette(IReadOnlyDictionary<string, string> palette)
    {
        if (Application.Current is null)
        {
            return;
        }

        var resources = Application.Current.Resources;
        foreach (var pair in palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(pair.Value);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[pair.Key] = brush;
        }
    }

    /// <summary>读取 Windows「应用模式」浅色 / 深色设置（注册表 AppsUseLightTheme）。</summary>
    private static bool IsSystemLightTheme()
    {
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                0);
            return value is int intValue && intValue != 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
