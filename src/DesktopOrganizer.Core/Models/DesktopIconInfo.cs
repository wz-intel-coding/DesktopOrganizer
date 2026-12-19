namespace DesktopOrganizer.Core.Models;

/// <summary>从桌面读取到的图标信息（运行时信息，不落库）。</summary>
public sealed class DesktopIconInfo
{
    /// <summary>文件系统路径；系统虚拟图标（此电脑、回收站等）为 null。</summary>
    public string? FilePath { get; init; }

    public string DisplayName { get; init; } = string.Empty;

    public bool IsFolder { get; init; }

    public bool IsVirtual => FilePath is null;

    public string MonitorId { get; init; } = string.Empty;

    /// <summary>相对所属显示器左上角的物理像素坐标（图标单元左上角）。</summary>
    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }
}
