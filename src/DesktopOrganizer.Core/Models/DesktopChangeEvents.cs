namespace DesktopOrganizer.Core.Models;

/// <summary>桌面图标集合变化事件参数。</summary>
public sealed class DesktopIconsChangedEventArgs : EventArgs
{
    public DesktopChangeKind Kind { get; init; }

    public string? FilePath { get; init; }

    public string? OldFilePath { get; init; }
}

/// <summary>桌面目录文件监控事件参数。</summary>
public sealed class DesktopFileChangedEventArgs : EventArgs
{
    public string FilePath { get; init; } = string.Empty;

    public string? OldFilePath { get; init; }

    public DesktopFileChangeKind Kind { get; init; }
}

/// <summary>桌面分组通过标题栏拖动 / 边缘缩放完成后的位置、尺寸与所属显示器变更（M3.2）。</summary>
public sealed class DesktopGroupBoundsChangedEventArgs : EventArgs
{
    public DesktopGroupBoundsChangedEventArgs(string groupId, string monitorId, PixelRect bounds)
    {
        GroupId = groupId;
        MonitorId = monitorId;
        Bounds = bounds;
    }

    public string GroupId { get; }

    public string MonitorId { get; }

    public PixelRect Bounds { get; }
}

/// <summary>桌面分组标题栏右键菜单操作请求（M3.1）。</summary>
public sealed class DesktopGroupActionRequestedEventArgs : EventArgs
{
    public DesktopGroupActionRequestedEventArgs(string groupId, DesktopGroupPanelAction action)
    {
        GroupId = groupId;
        Action = action;
    }

    public string GroupId { get; }

    public DesktopGroupPanelAction Action { get; }
}
