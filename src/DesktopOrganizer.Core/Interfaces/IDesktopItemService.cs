using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面项目归属记录管理。</summary>
public interface IDesktopItemService
{
    Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default);

    Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>将桌面项目归入分组；已归属其他分组时更新为当前分组。</summary>
    Task AssignToGroupAsync(string filePath, string displayName, string groupId, CancellationToken cancellationToken = default);

    /// <summary>从分组移除（图标恢复为未分组）。</summary>
    Task RemoveFromGroupAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>按给定顺序重写组内 SortOrder（0..n-1）。</summary>
    Task ReorderGroupAsync(string groupId, IReadOnlyList<string> orderedFilePaths, CancellationToken cancellationToken = default);

    /// <summary>桌面文件重命名后同步更新路径与显示名。</summary>
    Task SyncRenamedAsync(string oldFilePath, string newFilePath, string newDisplayName, CancellationToken cancellationToken = default);
}
