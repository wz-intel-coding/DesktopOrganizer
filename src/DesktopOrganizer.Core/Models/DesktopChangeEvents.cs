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
