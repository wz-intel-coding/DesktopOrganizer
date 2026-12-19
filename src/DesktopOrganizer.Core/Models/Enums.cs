namespace DesktopOrganizer.Core.Models;

/// <summary>桌面自动整理分类。</summary>
public enum DesktopItemCategory
{
    Application,
    Image,
    Document,
    Video,
    Folder,
    Other
}

/// <summary>日历星期起始日。</summary>
public enum WeekStartDay
{
    Sunday,
    Monday
}

/// <summary>界面主题。</summary>
public enum AppTheme
{
    Dark,
    Light,
    System
}

/// <summary>桌面图标集合变化类型。</summary>
public enum DesktopChangeKind
{
    Added,
    Removed,
    Renamed,
    Moved,
    Refreshed
}

/// <summary>桌面目录文件变化类型。</summary>
public enum DesktopFileChangeKind
{
    Created,
    Deleted,
    Renamed,
    Changed
}

/// <summary>桌面分组标题栏右键菜单操作（M3.1）。</summary>
public enum DesktopGroupPanelAction
{
    Rename,
    ToggleCollapse,
    ToggleLock,
    Delete
}
