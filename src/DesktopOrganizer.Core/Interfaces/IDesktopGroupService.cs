using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面分组管理。</summary>
public interface IDesktopGroupService
{
    Task<IReadOnlyList<DesktopGroup>> GetGroupsAsync(CancellationToken cancellationToken = default);

    Task<DesktopGroup> CreateGroupAsync(
        string name,
        string monitorId,
        PixelRect bounds,
        CancellationToken cancellationToken = default);

    Task RenameGroupAsync(string groupId, string newName, CancellationToken cancellationToken = default);

    Task DeleteGroupAsync(string groupId, CancellationToken cancellationToken = default);

    Task UpdateBoundsAsync(string groupId, int x, int y, int width, int height, CancellationToken cancellationToken = default);

    /// <summary>更新分组所属显示器与位置尺寸（M3.2 跨显示器拖动 / 缩放完成后保存）。</summary>
    Task UpdatePlacementAsync(string groupId, string monitorId, PixelRect bounds, CancellationToken cancellationToken = default);

    Task SetAppearanceAsync(string groupId, string backgroundColor, double opacity, CancellationToken cancellationToken = default);

    Task SetCollapsedAsync(string groupId, bool isCollapsed, CancellationToken cancellationToken = default);

    Task SetLockedAsync(string groupId, bool locked, CancellationToken cancellationToken = default);

    /// <summary>隐藏 / 显示全部分组；隐藏时归属记录保留，显示时按归属重新排布。</summary>
    Task SetAllVisibleAsync(bool visible, CancellationToken cancellationToken = default);
}
