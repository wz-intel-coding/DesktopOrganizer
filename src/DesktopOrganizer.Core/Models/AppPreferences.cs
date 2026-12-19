namespace DesktopOrganizer.Core.Models;

/// <summary>软件全局配置（持久化在 AppSettings 表）。</summary>
public sealed class AppPreferences
{
    public bool AutoStart { get; set; }

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    public string Language { get; set; } = "zh-CN";

    public string DisplayMode { get; set; } = "Default";

    public bool LayoutLocked { get; set; }

    public bool WidgetsVisible { get; set; } = true;

    public bool GroupsVisible { get; set; } = true;
}
