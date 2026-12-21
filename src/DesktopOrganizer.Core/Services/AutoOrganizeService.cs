using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>
/// M3.6 桌面自动整理（两段式：先预览，用户确认后执行）。
/// 处理所有未分组的桌面项目（含回收站 / 此电脑等系统虚拟图标，以 DesktopIconInfo.Key 作为归属标识）；
/// 仅更新归属记录与图标显示位置，不移动源文件。
/// </summary>
public sealed class AutoOrganizeService : IAutoOrganizeService
{
    private static readonly DesktopItemCategory[] CategoryOrder =
    [
        DesktopItemCategory.Application,
        DesktopItemCategory.Image,
        DesktopItemCategory.Document,
        DesktopItemCategory.Video,
        DesktopItemCategory.Folder,
        DesktopItemCategory.Other
    ];

    private readonly IDesktopIconHost _iconHost;
    private readonly IDesktopItemService _itemService;
    private readonly IDesktopGroupService _groupService;
    private readonly IMonitorService _monitorService;
    private readonly IAppLogger? _logger;

    public AutoOrganizeService(
        IDesktopIconHost iconHost,
        IDesktopItemService itemService,
        IDesktopGroupService groupService,
        IMonitorService monitorService,
        IAppLogger? logger = null)
    {
        _iconHost = iconHost ?? throw new ArgumentNullException(nameof(iconHost));
        _itemService = itemService ?? throw new ArgumentNullException(nameof(itemService));
        _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _logger = logger;
    }

    public DesktopItemCategory Classify(string filePath, bool isFolder) =>
        DesktopItemClassifier.Classify(filePath, isFolder);

    public async Task<AutoOrganizePreview> PreviewAsync(CancellationToken cancellationToken = default)
    {
        var icons = await _iconHost.GetIconsAsync(cancellationToken);
        var assignedKeys = (await _itemService.GetAllAsync(cancellationToken))
            .Select(item => item.FilePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groupNames = (await _groupService.GetGroupsAsync(cancellationToken))
            .Select(group => group.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 系统虚拟图标（回收站 / 此电脑 / 控制面板等）同样参与分类：统一使用 Key 作为归属标识
        var ungrouped = icons
            .Where(icon => !string.IsNullOrWhiteSpace(icon.Key) && !assignedKeys.Contains(icon.Key))
            .ToList();

        var categories = new List<AutoOrganizeCategory>();
        foreach (var category in CategoryOrder)
        {
            var items = ungrouped
                .Where(icon => Classify(icon.FilePath ?? string.Empty, icon.IsFolder) == category)
                .OrderBy(icon => icon.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(icon => icon.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (items.Count == 0)
            {
                continue;
            }

            var targetName = DesktopItemClassifier.GetTargetGroupName(category);
            categories.Add(new AutoOrganizeCategory
            {
                Category = category,
                TargetGroupName = targetName,
                TargetGroupExists = groupNames.Contains(targetName),
                Items = items
            });
        }

        return new AutoOrganizePreview { Categories = categories };
    }

    public async Task ApplyAsync(AutoOrganizePreview preview, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Categories.Count == 0)
        {
            return;
        }

        var monitor = _monitorService.GetPrimaryMonitor();
        var groups = await _groupService.GetGroupsAsync(cancellationToken);
        foreach (var category in preview.Categories)
        {
            if (category.Items.Count == 0)
            {
                continue;
            }

            var targetName = string.IsNullOrWhiteSpace(category.TargetGroupName)
                ? DesktopItemClassifier.GetTargetGroupName(category.Category)
                : category.TargetGroupName;
            var group = groups.FirstOrDefault(item =>
                string.Equals(item.Name, targetName, StringComparison.OrdinalIgnoreCase));
            if (group is null)
            {
                // D-1 / D-8：目标分组不存在时自动创建（同名已存在则复用）；M3-3：落点规避已有分组避免重叠
                var existingRects = groups
                    .Where(item => string.Equals(item.MonitorId, monitor.MonitorId, StringComparison.OrdinalIgnoreCase))
                    .Select(item => new PixelRect(item.X, item.Y, item.Width, item.Height))
                    .ToList();
                var bounds = DefaultGroupInitializer.FindNonOverlappingBounds(
                    monitor,
                    existingRects.Count,
                    existingRects);
                group = await _groupService.CreateGroupAsync(targetName, monitor.MonitorId, bounds, cancellationToken);
                groups = await _groupService.GetGroupsAsync(cancellationToken);
                _logger?.Info($"自动整理：已创建分类分组 {targetName}");
            }

            foreach (var icon in category.Items)
            {
                if (string.IsNullOrWhiteSpace(icon.Key))
                {
                    continue;
                }

                await _itemService.AssignToGroupAsync(icon.Key, icon.DisplayName, group.Id, cancellationToken);
            }
        }

        _logger?.Info("自动整理已按预览结果归类（仅更新归属记录与图标位置，未移动源文件）");
    }
}
