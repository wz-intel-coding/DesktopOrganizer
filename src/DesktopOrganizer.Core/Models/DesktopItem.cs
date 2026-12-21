namespace DesktopOrganizer.Core.Models;

/// <summary>桌面项目归属记录，对应 DesktopItems 表；仅已归入分组的项目才有记录。</summary>
public sealed class DesktopItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>图标 Key（DesktopIconInfo.Key）：文件系统项目为文件路径，系统虚拟图标为 shell:&lt;PIDL 十六进制&gt;。</summary>
    public string FilePath { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string GroupId { get; set; } = string.Empty;

    public int SortOrder { get; set; }
}
