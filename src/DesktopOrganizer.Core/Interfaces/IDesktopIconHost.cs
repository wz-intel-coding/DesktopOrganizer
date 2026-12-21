using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面图标宿主：枚举图标、读取位置、移动图标，并上报桌面壳层变化。</summary>
public interface IDesktopIconHost
{
    Task<IReadOnlyList<DesktopIconInfo>> GetIconsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 将指定图标移动到目标位置（相对所属显示器左上角的物理像素）。不移动文件。
    /// <paramref name="itemKey"/> 为 DesktopIconInfo.Key：文件系统图标为文件路径，系统虚拟图标（回收站等）为 shell 标识。
    /// 方案 A′ 下不提供单图标隐藏能力，折叠 / 隐藏分组通过移动图标回自由区实现（见 D-9）。
    /// </summary>
    Task<bool> SetIconPositionAsync(
        string itemKey,
        string monitorId,
        PixelPoint position,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 批量移动多个图标（用于拖动分组时实时跟随与最终排布）：在 UI 线程内依次移动并只刷新一次桌面快照，
    /// 返回成功移动的图标数量。
    /// </summary>
    Task<int> SetIconPositionsAsync(
        string monitorId,
        IReadOnlyList<DesktopIconMove> moves,
        CancellationToken cancellationToken = default);

    /// <summary>强制重新枚举桌面图标。</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);

    /// <summary>桌面图标新增 / 删除 / 重命名 / 移动或需全量刷新；FilePath 字段承载图标 Key（文件路径或虚拟图标标识）。</summary>
    event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged;

    /// <summary>Windows Explorer 重启或桌面 Shell 视图重建。</summary>
    event EventHandler? ShellRestarted;
}
