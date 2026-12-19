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

    /// <summary>是否已完成首次启动的默认分组初始化（M3.1）；置为 true 后即使用户删除全部默认分组也不会再次自动创建。</summary>
    public bool DefaultGroupsInitialized { get; set; }
}
