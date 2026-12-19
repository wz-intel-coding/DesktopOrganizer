using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

public interface IDesktopItemRepository
{
    Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default);

    Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default);

    Task UpsertAsync(DesktopItem item, CancellationToken cancellationToken = default);

    Task DeleteByFilePathAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>在单个事务中按 groupId 重写一组项目的 SortOrder。</summary>
    Task UpdateSortOrdersAsync(
        string groupId,
        IReadOnlyDictionary<string, int> sortOrderByItemId,
        CancellationToken cancellationToken = default);
}
