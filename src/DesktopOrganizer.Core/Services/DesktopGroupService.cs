using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>桌面分组管理服务（SQLite 仓储之上的业务校验与即时持久化）。</summary>
public sealed class DesktopGroupService : IDesktopGroupService
{
    private const int MaxNameLength = 30;

    private readonly IDesktopGroupRepository _repository;
    private readonly IAppSettingsService _settingsService;
    private readonly IAppLogger _logger;

    public DesktopGroupService(
        IDesktopGroupRepository repository,
        IAppSettingsService settingsService,
        IAppLogger logger)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<DesktopGroup>> GetGroupsAsync(CancellationToken cancellationToken = default) =>
        await _repository.GetAllAsync(cancellationToken);

    public async Task<DesktopGroup> CreateGroupAsync(
        string name,
        string monitorId,
        PixelRect bounds,
        CancellationToken cancellationToken = default)
    {
        var normalizedName = NormalizeName(name);
        if (string.IsNullOrWhiteSpace(monitorId))
        {
            throw new ArgumentException("显示器标识不能为空。", nameof(monitorId));
        }

        var existing = await _repository.GetAllAsync(cancellationToken);
        EnsureNameNotTaken(existing, normalizedName, excludeGroupId: null);
        var group = new DesktopGroup
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = normalizedName,
            MonitorId = monitorId,
            X = bounds.X,
            Y = bounds.Y,
            Width = Math.Max(GroupGridMetrics.MinGroupWidth, bounds.Width),
            Height = Math.Max(GroupGridMetrics.MinGroupHeight, bounds.Height),
            BackgroundColor = "#1F2A37",
            Opacity = 0.60,
            SortOrder = existing.Count == 0 ? 0 : existing.Max(item => item.SortOrder) + 1
        };
        await _repository.UpsertAsync(group, cancellationToken);
        _logger.Info($"创建分组：{group.Name}（{group.Id}）");
        return group;
    }

    public async Task RenameGroupAsync(string groupId, string newName, CancellationToken cancellationToken = default)
    {
        var group = await GetRequiredAsync(groupId, cancellationToken);
        var normalizedName = NormalizeName(newName);
        var existing = await _repository.GetAllAsync(cancellationToken);
        EnsureNameNotTaken(existing, normalizedName, excludeGroupId: group.Id);
        group.Name = normalizedName;
        await _repository.UpsertAsync(group, cancellationToken);
    }

    public async Task DeleteGroupAsync(string groupId, CancellationToken cancellationToken = default)
    {
        var group = await GetRequiredAsync(groupId, cancellationToken);
        await _repository.DeleteAsync(groupId, cancellationToken);
        _logger.Info($"删除分组：{group.Name}（{groupId}），组内图标由外键级联恢复为未分组");
    }

    public async Task UpdateBoundsAsync(
        string groupId,
        int x,
        int y,
        int width,
        int height,
        CancellationToken cancellationToken = default)
    {
        var group = await GetRequiredAsync(groupId, cancellationToken);
        group.X = x;
        group.Y = y;
        group.Width = Math.Max(GroupGridMetrics.MinGroupWidth, width);
        group.Height = Math.Max(GroupGridMetrics.MinGroupHeight, height);
        await _repository.UpsertAsync(group, cancellationToken);
    }

    public async Task UpdatePlacementAsync(
        string groupId,
        string monitorId,
        PixelRect bounds,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(monitorId))
        {
            throw new ArgumentException("显示器标识不能为空。", nameof(monitorId));
        }

        var group = await GetRequiredAsync(groupId, cancellationToken);
        group.MonitorId = monitorId;
        group.X = bounds.X;
        group.Y = bounds.Y;
        group.Width = Math.Max(GroupGridMetrics.MinGroupWidth, bounds.Width);
        group.Height = Math.Max(GroupGridMetrics.MinGroupHeight, bounds.Height);
        await _repository.UpsertAsync(group, cancellationToken);
    }

    public async Task SetAppearanceAsync(
        string groupId,
        string backgroundColor,
        double opacity,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidHexColor(backgroundColor))
        {
            throw new ArgumentException("背景颜色必须为 #RRGGBB 格式。", nameof(backgroundColor));
        }

        if (opacity < 0.0 || opacity > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), "透明度必须在 0.0 到 1.0 之间。");
        }

        var group = await GetRequiredAsync(groupId, cancellationToken);
        group.BackgroundColor = backgroundColor;
        group.Opacity = opacity;
        await _repository.UpsertAsync(group, cancellationToken);
    }

    public async Task SetCollapsedAsync(string groupId, bool isCollapsed, CancellationToken cancellationToken = default)
    {
        var group = await GetRequiredAsync(groupId, cancellationToken);
        group.IsCollapsed = isCollapsed;
        await _repository.UpsertAsync(group, cancellationToken);
    }

    public async Task SetLockedAsync(string groupId, bool locked, CancellationToken cancellationToken = default)
    {
        var group = await GetRequiredAsync(groupId, cancellationToken);
        group.IsLocked = locked;
        await _repository.UpsertAsync(group, cancellationToken);
    }

    public async Task SetAllVisibleAsync(bool visible, CancellationToken cancellationToken = default)
    {
        var preferences = await _settingsService.LoadAsync(cancellationToken);
        preferences.GroupsVisible = visible;
        await _settingsService.SaveAsync(preferences, cancellationToken);
        _logger.Info($"全部桌面分组可见性设为：{visible}");
    }

    private async Task<DesktopGroup> GetRequiredAsync(string groupId, CancellationToken cancellationToken)
    {
        var group = await _repository.GetByIdAsync(groupId, cancellationToken);
        return group ?? throw new InvalidOperationException($"分组不存在：{groupId}");
    }

    private static string NormalizeName(string name)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            throw new ArgumentException("分组名称不能为空。", nameof(name));
        }

        if (normalized.Length > MaxNameLength)
        {
            throw new ArgumentException($"分组名称不能超过 {MaxNameLength} 个字符。", nameof(name));
        }

        return normalized;
    }

    /// <summary>D-8：不允许重名（忽略首尾空白已由 NormalizeName 处理，不区分大小写）；重命名时排除自身。</summary>
    private static void EnsureNameNotTaken(
        IReadOnlyList<DesktopGroup> existing,
        string normalizedName,
        string? excludeGroupId)
    {
        foreach (var group in existing)
        {
            if (excludeGroupId is not null && string.Equals(group.Id, excludeGroupId, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(group.Name, normalizedName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"已存在同名分组：{normalizedName}。", nameof(normalizedName));
            }
        }
    }

    private static bool IsValidHexColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length != 7 || value[0] != '#')
        {
            return false;
        }

        for (int i = 1; i < value.Length; i++)
        {
            if (!Uri.IsHexDigit(value[i]))
            {
                return false;
            }
        }

        return true;
    }
}
