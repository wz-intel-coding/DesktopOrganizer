namespace DesktopOrganizer.Core.Models;

/// <summary>从桌面读取到的图标信息（运行时信息，不落库）。</summary>
public sealed class DesktopIconInfo
{
    /// <summary>系统虚拟图标（无文件系统路径）Key 的前缀，后接 PIDL 字节的十六进制字符串。</summary>
    public const string VirtualKeyPrefix = "shell:";

    /// <summary>文件系统路径；系统虚拟图标（此电脑、回收站等）为 null。</summary>
    public string? FilePath { get; init; }

    /// <summary>
    /// 图标唯一标识（由图标宿主提供）：文件系统图标为文件路径；系统虚拟图标为 <c>shell:&lt;PIDL 十六进制&gt;</c>。
    /// 未显式设置时回退为 <see cref="FilePath"/>（便于测试与普通文件图标）。
    /// </summary>
    public string? ItemKey { get; init; }

    /// <summary>分组归属、图标移动与事件识别统一使用的标识。</summary>
    public string Key => !string.IsNullOrWhiteSpace(ItemKey) ? ItemKey! : FilePath ?? string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public bool IsFolder { get; init; }

    public bool IsVirtual => string.IsNullOrWhiteSpace(FilePath);

    public string MonitorId { get; init; } = string.Empty;

    /// <summary>相对所属显示器左上角的物理像素坐标（图标单元左上角）。</summary>
    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }
}
