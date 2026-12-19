using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>桌面项目归属记录服务：归属、移出、排序、重命名同步，所有变更即时写库。</summary>
public sealed class DesktopItemService : IDesktopItemService
{
    private readonly IDesktopItemRepository _repository;

    public DesktopItemService(IDesktopItemRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await _repository.GetAllAsync(cancellationToken);

    public async Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default) =>
        await _repository.GetByGroupAsync(groupId, cancellationToken);

    public async Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default) =>
        await _repository.GetByFilePathAsync(filePath, cancellationToken);

    public async Task AssignToGroupAsync(
        string filePath,
        string displayName,
        string groupId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("文件路径不能为空。", nameof(filePath));
        }

        if (string.IsNullOrWhiteSpace(groupId))
        {
            throw new ArgumentException("分组标识不能为空。", nameof(groupId));
        }

        var existing = await _repository.GetByFilePathAsync(filePath, cancellationToken);
        if (existing is not null && string.Equals(existing.GroupId, groupId, StringComparison.Ordinal))
        {
            if (!string.Equals(existing.DisplayName, displayName, StringComparison.Ordinal))
            {
                existing.DisplayName = displayName;
                await _repository.UpsertAsync(existing, cancellationToken);
            }

            return;
        }

        var groupItems = await _repository.GetByGroupAsync(groupId, cancellationToken);
        var nextSortOrder = groupItems.Count == 0 ? 0 : groupItems.Max(item => item.SortOrder) + 1;
        if (existing is null)
        {
            await _repository.UpsertAsync(
                new DesktopItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    FilePath = filePath,
                    DisplayName = displayName,
                    GroupId = groupId,
                    SortOrder = nextSortOrder
                },
                cancellationToken);
        }
        else
        {
            existing.GroupId = groupId;
            existing.DisplayName = displayName;
            existing.SortOrder = nextSortOrder;
            await _repository.UpsertAsync(existing, cancellationToken);
        }
    }

    public Task RemoveFromGroupAsync(string filePath, CancellationToken cancellationToken = default) =>
        _repository.DeleteByFilePathAsync(filePath, cancellationToken);

    public async Task ReorderGroupAsync(
        string groupId,
        IReadOnlyList<string> orderedFilePaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderedFilePaths);
        var items = await _repository.GetByGroupAsync(groupId, cancellationToken);
        if (items.Count == 0)
        {
            return;
        }

        var byPath = new Dictionary<string, DesktopItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            byPath[item.FilePath] = item;
        }

        var orders = new Dictionary<string, int>(StringComparer.Ordinal);
        var order = 0;
        foreach (var path in orderedFilePaths)
        {
            if (byPath.TryGetValue(path, out var item) && !orders.ContainsKey(item.Id))
            {
                orders[item.Id] = order++;
            }
        }

        foreach (var item in items)
        {
            if (!orders.ContainsKey(item.Id))
            {
                orders[item.Id] = order++;
            }
        }

        await _repository.UpdateSortOrdersAsync(groupId, orders, cancellationToken);
    }

    public async Task SyncRenamedAsync(
        string oldFilePath,
        string newFilePath,
        string newDisplayName,
        CancellationToken cancellationToken = default)
    {
        var item = await _repository.GetByFilePathAsync(oldFilePath, cancellationToken);
        if (item is null)
        {
            return;
        }

        var existingNew = await _repository.GetByFilePathAsync(newFilePath, cancellationToken);
        if (existingNew is not null && !string.Equals(existingNew.Id, item.Id, StringComparison.Ordinal))
        {
            return;
        }

        item.FilePath = newFilePath;
        item.DisplayName = newDisplayName;
        await _repository.UpsertAsync(item, cancellationToken);
    }
}
