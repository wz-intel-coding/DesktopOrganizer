using System.IO;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace DesktopOrganizer.Desktop.DesktopItems;

/// <summary>
/// 分组数据 ↔ 原生桌面图标位置的同步协调器：
/// 启动 / Explorer 重启时恢复分组面板与图标排布；拖拽结束判定归属与排序；桌面文件增删改名同步；折叠分组不参与归属判定。
/// </summary>
public sealed class DesktopLayoutCoordinator : IDisposable
{
    private readonly IDesktopGroupService _groupService;
    private readonly IDesktopItemService _itemService;
    private readonly IDesktopIconHost _iconHost;
    private readonly IDesktopGroupPanelHost _panelHost;
    private readonly IMonitorService _monitorService;
    private readonly IAppSettingsService _settingsService;
    private readonly IAppLogger? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, SavedGroupPlacement> _missingMonitorPlacements = new(StringComparer.Ordinal);
    private DateTime _lastReloadUtc = DateTime.MinValue;
    private bool _groupsVisible = true;
    private bool _disposed;

    // 拖动 / 缩放分组过程中的实时图标跟随：只处理最新边界，且拖动结束（BoundsChanged）后丢弃过期预览
    private string? _liveBoundsGroupId;
    private string? _liveBoundsMonitorId;
    private PixelRect _liveBounds;
    private long _liveBoundsVersion;
    private bool _liveBoundsPending;
    private bool _liveBoundsProcessing;

    // 显示器拓扑 / 分辨率 / DPI 变化期间（系统会自动搬移跨屏或越界图标）抑制图标移动 / 删除事件，避免被误判为用户拖动
    private string _lastKnownMonitorSignature = string.Empty;
    private DateTime _suppressIconMoveUntilUtc = DateTime.MinValue;

    public DesktopLayoutCoordinator(
        IDesktopGroupService groupService,
        IDesktopItemService itemService,
        IDesktopIconHost iconHost,
        IDesktopGroupPanelHost panelHost,
        IMonitorService monitorService,
        IAppSettingsService settingsService,
        IAppLogger? logger = null)
    {
        _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
        _itemService = itemService ?? throw new ArgumentNullException(nameof(itemService));
        _iconHost = iconHost ?? throw new ArgumentNullException(nameof(iconHost));
        _panelHost = panelHost ?? throw new ArgumentNullException(nameof(panelHost));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _logger = logger;

        _iconHost.IconsChanged += OnIconsChanged;
        _iconHost.ShellRestarted += OnShellRestarted;
        _panelHost.BoundsChanged += OnPanelBoundsChanged;
        _panelHost.BoundsChanging += OnPanelBoundsChanging;
        _monitorService.MonitorsChanged += OnMonitorsChanged;
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        ReloadAndApplyAsync(cancellationToken);

    /// <summary>加载分组与归属记录，显示 / 更新全部分组面板，并对齐展开分组的图标排布（groupsVisible=false 时只隐藏不排布）。</summary>
    public async Task ReloadAndApplyAsync(CancellationToken cancellationToken = default, bool force = false)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed || (!force && (DateTime.UtcNow - _lastReloadUtc).TotalMilliseconds < 300))
            {
                return;
            }

            var groups = await _groupService.GetGroupsAsync(cancellationToken);
            var icons = await _iconHost.GetIconsAsync(cancellationToken);
            if (icons.Count == 0)
            {
                // 桌面 Shell 暂不可用（如 Explorer 重启中间态）：不做对账，避免误删归属记录
                return;
            }

            var preferences = await _settingsService.LoadAsync(cancellationToken);
            _groupsVisible = preferences.GroupsVisible;
            if (_lastKnownMonitorSignature.Length == 0)
            {
                _lastKnownMonitorSignature = BuildMonitorSignature(_monitorService.GetMonitors());
            }

            var iconsByKey = BuildIconMap(icons);
            var groupIds = groups.Select(group => group.Id).ToHashSet(StringComparer.Ordinal);

            // 对账 DesktopItems：清理已删除文件、同步显示名（FilePath 字段承载图标 Key：文件路径或虚拟图标标识）
            var items = await _itemService.GetAllAsync(cancellationToken);
            foreach (var item in items)
            {
                if (!groupIds.Contains(item.GroupId))
                {
                    continue;
                }

                if (!iconsByKey.TryGetValue(item.FilePath, out var icon))
                {
                    await _itemService.RemoveFromGroupAsync(item.FilePath, cancellationToken);
                    continue;
                }

                if (!string.Equals(item.DisplayName, icon.DisplayName, StringComparison.Ordinal))
                {
                    await _itemService.AssignToGroupAsync(item.FilePath, icon.DisplayName, item.GroupId, cancellationToken);
                }
            }

            // 重建面板：先隐藏再按当前分组显示（groupsVisible=false 时保持全部隐藏）
            await _panelHost.HideAllPanelsAsync(cancellationToken);
            if (_groupsVisible)
            {
                foreach (var group in groups)
                {
                    await _panelHost.ShowPanelAsync(ToPanelDescriptor(group), cancellationToken);
                }
            }

            // 展开分组按 SortOrder 重新排布图标（折叠分组图标保持在桌面自由区；隐藏全部分组时不移动图标）
            icons = await _iconHost.GetIconsAsync(cancellationToken);
            if (_groupsVisible)
            {
                foreach (var group in groups.Where(group => !group.IsCollapsed))
                {
                    await ArrangeGroupIconsCoreAsync(group, icons, cancellationToken, allowAutoGrow: true);
                }
            }

            _lastReloadUtc = DateTime.UtcNow;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>对指定分组执行图标排布（展开分组排入内容区；折叠分组由 M3 折叠交互负责移回自由区）。</summary>
    public async Task ArrangeGroupIconsAsync(string groupId, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var groups = await _groupService.GetGroupsAsync(cancellationToken);
            var group = groups.FirstOrDefault(item => string.Equals(item.Id, groupId, StringComparison.Ordinal));
            if (group is null)
            {
                return;
            }

            var icons = await _iconHost.GetIconsAsync(cancellationToken);
            if (!group.IsCollapsed)
            {
                await ArrangeGroupIconsCoreAsync(group, icons, cancellationToken, allowAutoGrow: true);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>分组数据发生变化（创建 / 重命名 / 删除 / 锁定 / 折叠）后触发，供管理界面刷新。</summary>
    public event EventHandler? GroupsChanged;

    /// <summary>管理入口创建分组并立即显示其桌面面板（D-8 重名校验由分组服务执行）。</summary>
    public async Task<DesktopGroup?> CreateGroupAsync(
        string name,
        string monitorId,
        PixelRect bounds,
        CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        DesktopGroup group;
        try
        {
            group = await _groupService.CreateGroupAsync(name, monitorId, bounds, cancellationToken);
            if (_groupsVisible)
            {
                await _panelHost.ShowPanelAsync(ToPanelDescriptor(group), cancellationToken);
            }

            _logger?.Info($"已创建分组：{group.Name}");
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
        return group;
    }

    /// <summary>管理入口重命名分组并刷新对应桌面面板（D-8 查重由分组服务执行）。</summary>
    public async Task RenameGroupAsync(string groupId, string newName, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _groupService.RenameGroupAsync(groupId, newName, cancellationToken);
            await RefreshPanelCoreAsync(groupId, cancellationToken);
            _logger?.Info($"已重命名分组：{groupId} → {newName.Trim()}");
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>管理入口删除分组：级联删除归属记录（图标恢复未分组）并隐藏对应桌面面板。</summary>
    public async Task DeleteGroupAsync(string groupId, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _groupService.DeleteGroupAsync(groupId, cancellationToken);
            await _panelHost.HidePanelAsync(groupId, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>管理入口切换分组锁定状态并刷新对应桌面面板。</summary>
    public async Task SetLockedAsync(string groupId, bool locked, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _groupService.SetLockedAsync(groupId, locked, cancellationToken);
            await RefreshPanelCoreAsync(groupId, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>管理入口切换分组折叠状态：面板缩为标题栏 / 恢复尺寸，展开时重新排布组内图标。</summary>
    public async Task SetCollapsedAsync(string groupId, bool collapsed, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _groupService.SetCollapsedAsync(groupId, collapsed, cancellationToken);
            var group = await RefreshPanelCoreAsync(groupId, cancellationToken);
            if (group is not null && _groupsVisible)
            {
                if (group.IsCollapsed)
                {
                    // D-9：折叠时将组内图标移回所属显示器桌面自由区（归属记录保留）
                    await ReleaseGroupIconsToFreeAreaCoreAsync(group, cancellationToken);
                }
                else
                {
                    // D-9：展开时按归属与 SortOrder 将仍在组内的图标移回分组内容区
                    var icons = await _iconHost.GetIconsAsync(cancellationToken);
                    await ArrangeGroupIconsCoreAsync(group, icons, cancellationToken, allowAutoGrow: true);
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>M3.5：隐藏 / 显示全部分组（隐藏时组内图标移回桌面自由区并保留归属；显示时重新显示面板并排布；持久化到 groupsVisible）。</summary>
    public async Task SetAllGroupsVisibleAsync(bool visible, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return;
            }

            await _groupService.SetAllVisibleAsync(visible, cancellationToken);
            _groupsVisible = visible;
            if (!visible)
            {
                var groups = await _groupService.GetGroupsAsync(cancellationToken);
                foreach (var group in groups)
                {
                    // 面板将全部隐藏，释放图标时无需再避开分组面板区域
                    await ReleaseGroupIconsToFreeAreaCoreAsync(group, cancellationToken, excludePanels: false);
                }

                await _panelHost.HideAllPanelsAsync(cancellationToken);
                _logger?.Info("已隐藏全部分组：组内图标移回桌面自由区，归属记录保留");
            }
            else
            {
                var groups = await _groupService.GetGroupsAsync(cancellationToken);
                foreach (var group in groups)
                {
                    await _panelHost.ShowPanelAsync(ToPanelDescriptor(group), cancellationToken);
                }

                var icons = await _iconHost.GetIconsAsync(cancellationToken);
                foreach (var group in groups.Where(item => !item.IsCollapsed))
                {
                    await ArrangeGroupIconsCoreAsync(group, icons, cancellationToken, allowAutoGrow: true);
                }

                _logger?.Info("已显示全部分组并按归属排布图标");
            }
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>M3.4：更新分组标题栏颜色（Opacity 字段保留不变，不在 UI 暴露）并即时刷新面板。</summary>
    public async Task SetAppearanceAsync(string groupId, string backgroundColor, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return;
            }

            var existing = (await _groupService.GetGroupsAsync(cancellationToken))
                .FirstOrDefault(item => string.Equals(item.Id, groupId, StringComparison.Ordinal));
            if (existing is null)
            {
                return;
            }

            await _groupService.SetAppearanceAsync(groupId, backgroundColor, existing.Opacity, cancellationToken);
            await RefreshPanelCoreAsync(groupId, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// M3-2：外部服务（如自动整理）直接通过分组服务创建分组 / 写入归属后，只刷新受影响分组的面板与图标排布，
    /// 不重建其他分组面板、不重排无关分组图标（避免全量重载导致无关图标跳动）。
    /// </summary>
    public async Task RefreshGroupsAfterExternalChangeAsync(
        IReadOnlyList<string> groupIds,
        CancellationToken cancellationToken = default)
    {
        if (_disposed || groupIds.Count == 0)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return;
            }

            var groups = await _groupService.GetGroupsAsync(cancellationToken);
            foreach (var groupId in groupIds)
            {
                var group = groups.FirstOrDefault(item => string.Equals(item.Id, groupId, StringComparison.Ordinal));
                if (group is null)
                {
                    continue;
                }

                if (_groupsVisible)
                {
                    await _panelHost.ShowPanelAsync(ToPanelDescriptor(group), cancellationToken);
                    if (!group.IsCollapsed)
                    {
                        var icons = await _iconHost.GetIconsAsync(cancellationToken);
                        await ArrangeGroupIconsCoreAsync(group, icons, cancellationToken, allowAutoGrow: true);
                    }
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        GroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<DesktopGroup?> RefreshPanelCoreAsync(string groupId, CancellationToken cancellationToken)
    {
        var group = (await _groupService.GetGroupsAsync(cancellationToken))
            .FirstOrDefault(item => string.Equals(item.Id, groupId, StringComparison.Ordinal));
        if (group is not null && _groupsVisible)
        {
            await _panelHost.UpdatePanelAsync(ToPanelDescriptor(group), cancellationToken);
        }

        return group;
    }

    public async Task UpdateGroupPanelAsync(DesktopGroup group, CancellationToken cancellationToken = default)
    {
        if (_disposed || group is null)
        {
            return;
        }

        await _panelHost.UpdatePanelAsync(ToPanelDescriptor(group), cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _liveBoundsVersion++;
        _liveBoundsPending = false;
        _iconHost.IconsChanged -= OnIconsChanged;
        _iconHost.ShellRestarted -= OnShellRestarted;
        _panelHost.BoundsChanged -= OnPanelBoundsChanged;
        _panelHost.BoundsChanging -= OnPanelBoundsChanging;
        _monitorService.MonitorsChanged -= OnMonitorsChanged;
        _gate.Dispose();
    }

    private void OnMonitorsChanged(object? sender, EventArgs e)
    {
        // 显示器热插拔 / 分辨率变化时系统会先自动搬移跨屏图标，抑制窗口内忽略这些系统位移
        _suppressIconMoveUntilUtc = DateTime.UtcNow.AddSeconds(2);
        _ = HandleMonitorsChangedAsync();
    }

    /// <summary>
    /// M5.2 显示器变化（热插拔 / 分辨率 / DPI / 排列变化）：
    /// 1) 原显示器恢复时，把曾迁移的分组还原回原显示器原位置（按新工作区钳制）；
    /// 2) 分组所属显示器消失时迁移到主显示器可视区域并记住原位置（不丢失数据）；
    /// 3) 分组越出工作区时钳制并保存；最后重建面板并重排图标。
    /// </summary>
    public async Task HandleMonitorsChangedAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        var changed = false;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return;
            }

            var monitors = _monitorService.GetMonitors();
            if (monitors.Count == 0)
            {
                return;
            }

            var primary = monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? monitors[0];
            var groups = await _groupService.GetGroupsAsync(cancellationToken);

            // 1) 原显示器恢复：优先还原迁移前的原位置
            foreach (var group in groups)
            {
                if (!_missingMonitorPlacements.TryGetValue(group.Id, out var saved))
                {
                    continue;
                }

                var restoredMonitor = monitors.FirstOrDefault(monitor =>
                    string.Equals(monitor.MonitorId, saved.MonitorId, StringComparison.OrdinalIgnoreCase));
                if (restoredMonitor is null)
                {
                    continue;
                }

                var restoredBounds = ClampGroupBounds(restoredMonitor, saved.Bounds);
                await _groupService.UpdatePlacementAsync(group.Id, restoredMonitor.MonitorId, restoredBounds, cancellationToken);
                _missingMonitorPlacements.Remove(group.Id);
                changed = true;
                _logger?.Info($"显示器已恢复，分组 {group.Name} 还原至 {restoredMonitor.MonitorId} ({restoredBounds.X},{restoredBounds.Y})");
            }

            // 2) 迁移缺失显示器的分组 + 3) 钳制越界分组
            groups = await _groupService.GetGroupsAsync(cancellationToken);
            var icons = await _iconHost.GetIconsAsync(cancellationToken);
            var iconMap = BuildIconMap(icons);
            var allItems = await _itemService.GetAllAsync(cancellationToken);
            var primaryGroupRects = groups
                .Where(group => string.Equals(group.MonitorId, primary.MonitorId, StringComparison.OrdinalIgnoreCase))
                .Select(group => new PixelRect(group.X, group.Y, group.Width, group.Height))
                .ToList();
            foreach (var group in groups)
            {
                var bounds = new PixelRect(group.X, group.Y, group.Width, group.Height);
                var monitor = monitors.FirstOrDefault(item =>
                    string.Equals(item.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase));
                if (monitor is null)
                {
                    _missingMonitorPlacements[group.Id] = new SavedGroupPlacement(group.MonitorId, bounds);
                    var migrated = ComputeMigratedBounds(
                        group,
                        bounds,
                        primary,
                        primaryGroupRects,
                        icons,
                        iconMap,
                        allItems);
                    await _groupService.UpdatePlacementAsync(group.Id, primary.MonitorId, migrated, cancellationToken);
                    primaryGroupRects.Add(migrated);
                    changed = true;
                    _logger?.Warn($"显示器 {group.MonitorId} 已断开，分组 {group.Name} 已迁移至主显示器 ({migrated.X},{migrated.Y})");
                    continue;
                }

                var clamped = ClampGroupBounds(monitor, bounds);
                if (clamped != bounds)
                {
                    await _groupService.UpdatePlacementAsync(group.Id, monitor.MonitorId, clamped, cancellationToken);
                    changed = true;
                    _logger?.Info($"分组 {group.Name} 超出工作区，已钳制为 ({clamped.X},{clamped.Y}) {clamped.Width}×{clamped.Height}");
                }
            }

            _lastKnownMonitorSignature = BuildMonitorSignature(monitors);
            _suppressIconMoveUntilUtc = DateTime.UtcNow.AddSeconds(1.5);
        }
        finally
        {
            _gate.Release();
        }

        if (changed)
        {
            await ReloadAndApplyAsync(force: true);
            GroupsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 计算缺失显示器分组的迁移落点：优先使用钳制后的原相对位置；若该位置在主显示器上被已有图标占满或与其他分组重叠，
    /// 则借助 GroupAutoFitLayout 在工作区内寻找能容纳组内图标且避开其他分组 / 图标的落点。
    /// </summary>
    private static PixelRect ComputeMigratedBounds(
        DesktopGroup group,
        PixelRect originalBounds,
        MonitorDescriptor primary,
        IReadOnlyList<PixelRect> primaryGroupRects,
        IReadOnlyList<DesktopIconInfo> icons,
        IReadOnlyDictionary<string, DesktopIconInfo> iconMap,
        IReadOnlyList<DesktopItem> allItems)
    {
        var fallback = ClampGroupBounds(primary, originalBounds);
        if (icons.Count == 0)
        {
            return fallback;
        }

        var groupItemKeys = allItems
            .Where(item => string.Equals(item.GroupId, group.Id, StringComparison.Ordinal) &&
                           iconMap.ContainsKey(item.FilePath))
            .Select(item => item.FilePath)
            .ToList();
        var requiredSlots = Math.Max(1, groupItemKeys.Count);
        var groupKeySet = groupItemKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var primaryIcons = icons
            .Where(icon => string.Equals(icon.MonitorId, primary.MonitorId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var referenceIcon = primaryIcons.FirstOrDefault() ?? icons.FirstOrDefault();
        var cellWidth = referenceIcon?.Width > 0 ? referenceIcon.Width : 115;
        var cellHeight = referenceIcon?.Height > 0 ? referenceIcon.Height : 117;
        var latticeOriginX = ComputeLatticeOrigin(primaryIcons.Select(icon => icon.X), cellWidth);
        var latticeOriginY = ComputeLatticeOrigin(primaryIcons.Select(icon => icon.Y), cellHeight);
        var occupied = new HashSet<(int X, int Y)>();
        foreach (var icon in primaryIcons)
        {
            if (!groupKeySet.Contains(icon.Key))
            {
                occupied.Add((icon.X, icon.Y));
            }
        }

        var fitted = GroupAutoFitLayout.FindBounds(
            primary,
            fallback,
            primaryGroupRects,
            latticeOriginX,
            latticeOriginY,
            cellWidth,
            cellHeight,
            occupied,
            requiredSlots,
            avoidOccupiedArea: true);
        if (fitted is null)
        {
            // 无法完全避开其它桌面图标时，退回只保证分组内容区有足够空槽位的落点
            fitted = GroupAutoFitLayout.FindBounds(
                primary,
                fallback,
                primaryGroupRects,
                latticeOriginX,
                latticeOriginY,
                cellWidth,
                cellHeight,
                occupied,
                requiredSlots);
        }

        return fitted ?? fallback;
    }

    private static PixelRect ClampGroupBounds(MonitorDescriptor monitor, PixelRect bounds)
    {
        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workWidth = Math.Max(1, monitor.WorkArea.Width);
        var workHeight = Math.Max(1, monitor.WorkArea.Height);
        var width = Math.Min(Math.Max(GroupGridMetrics.MinGroupWidth, bounds.Width), workWidth);
        var height = Math.Min(Math.Max(GroupGridMetrics.MinGroupHeight, bounds.Height), workHeight);
        var x = Math.Clamp(bounds.X, workLeft, workLeft + Math.Max(0, workWidth - width));
        var y = Math.Clamp(bounds.Y, workTop, workTop + Math.Max(0, workHeight - height));
        return new PixelRect(x, y, width, height);
    }

    private void OnIconsChanged(object? sender, DesktopIconsChangedEventArgs e)
    {
        _ = HandleIconsChangedAsync(e);
    }

    private sealed record SavedGroupPlacement(string MonitorId, PixelRect Bounds);

    private void OnShellRestarted(object? sender, EventArgs e)
    {
        _ = ReloadAndApplyAsync();
    }

    private void OnPanelBoundsChanged(object? sender, DesktopGroupBoundsChangedEventArgs e)
    {
        // 拖动结束：使任何尚未执行的实时预览失效，避免旧预览在最终保存 / 排布之后把图标移回旧位置
        _liveBoundsVersion++;
        _liveBoundsPending = false;
        _ = HandlePanelBoundsChangedAsync(e);
    }

    private void OnPanelBoundsChanging(object? sender, DesktopGroupBoundsChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        _liveBoundsVersion++;
        _liveBoundsGroupId = e.GroupId;
        _liveBoundsMonitorId = e.MonitorId;
        _liveBounds = e.Bounds;
        _liveBoundsPending = true;
        if (!_liveBoundsProcessing)
        {
            _ = ProcessLiveBoundsAsync();
        }
    }

    /// <summary>合并处理拖动期间的实时边界：只保留最新一次，串行排布组内图标（不落库、不重建面板）。</summary>
    private async Task ProcessLiveBoundsAsync()
    {
        _liveBoundsProcessing = true;
        try
        {
            // 立即让出 UI 线程：BoundsChanging 在面板窗口过程内触发，避免在鼠标移动消息处理中同步排布图标
            await Task.Yield();
            while (!_disposed && _liveBoundsPending)
            {
                _liveBoundsPending = false;
                var version = _liveBoundsVersion;
                var groupId = _liveBoundsGroupId;
                var monitorId = _liveBoundsMonitorId;
                var bounds = _liveBounds;
                if (string.IsNullOrWhiteSpace(groupId) || string.IsNullOrWhiteSpace(monitorId))
                {
                    continue;
                }

                await ApplyLiveBoundsPreviewAsync(groupId, monitorId, bounds, version);
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("拖动分组实时排布图标失败", ex);
        }
        finally
        {
            _liveBoundsProcessing = false;
            if (!_disposed && _liveBoundsPending)
            {
                _ = ProcessLiveBoundsAsync();
            }
        }
    }

    private async Task ApplyLiveBoundsPreviewAsync(string groupId, string monitorId, PixelRect bounds, long version)
    {
        if (_disposed || !_groupsVisible || version != _liveBoundsVersion)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (_disposed || !_groupsVisible || version != _liveBoundsVersion)
            {
                return;
            }

            var groups = await _groupService.GetGroupsAsync();
            var existing = groups.FirstOrDefault(group => string.Equals(group.Id, groupId, StringComparison.Ordinal));
            if (existing is null || existing.IsCollapsed)
            {
                return;
            }

            // 临时分组副本：仅用于按拖动中的面板边界实时排布图标，不写数据库，也不重建面板窗口
            var transient = new DesktopGroup
            {
                Id = existing.Id,
                Name = existing.Name,
                MonitorId = monitorId,
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.Width,
                Height = bounds.Height,
                BackgroundColor = existing.BackgroundColor,
                Opacity = existing.Opacity,
                IsCollapsed = false,
                IsLocked = existing.IsLocked,
                SortOrder = existing.SortOrder
            };
            var icons = await _iconHost.GetIconsAsync();
            await ArrangeGroupIconsCoreAsync(transient, icons, allowAutoGrow: false, isLivePreview: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// M3.2：用户拖动标题栏或缩放边缘完成后的持久化：
    /// 保存新所属显示器与位置尺寸（跨显示器时 MonitorId 一并更新），刷新面板并重新排布展开分组的图标。
    /// </summary>
    private async Task HandlePanelBoundsChangedAsync(DesktopGroupBoundsChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await _gate.WaitAsync();
            DesktopGroup? group = null;
            try
            {
                if (_disposed)
                {
                    return;
                }

                await _groupService.UpdatePlacementAsync(e.GroupId, e.MonitorId, e.Bounds);
                group = await RefreshPanelCoreAsync(e.GroupId, CancellationToken.None);
                if (group is not null && !group.IsCollapsed)
                {
                    var icons = await _iconHost.GetIconsAsync();
                    await ArrangeGroupIconsCoreAsync(group, icons);
                }
            }
            finally
            {
                _gate.Release();
            }

            if (group is not null)
            {
                _logger?.Info(
                    $"分组位置 / 尺寸已更新：{group.Name} @ {group.MonitorId} ({group.X},{group.Y}) {group.Width}×{group.Height}");
            }

            GroupsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger?.Error("保存分组位置 / 尺寸失败", ex);
        }
    }

    private async Task HandleIconsChangedAsync(DesktopIconsChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (e.Kind == DesktopChangeKind.Refreshed)
            {
                await ReloadAndApplyAsync();
                return;
            }

            // 显示器拓扑变化前后，系统会自动搬移跨屏图标：此期间忽略移动 / 重命名 / 删除事件，
            // 交由 HandleMonitorsChangedAsync 统一迁移分组并重排图标，避免误删归属记录
            if (DateTime.UtcNow < _suppressIconMoveUntilUtc)
            {
                return;
            }

            var currentMonitors = _monitorService.GetMonitors();
            if (currentMonitors.Count > 0 && _lastKnownMonitorSignature.Length > 0 &&
                !string.Equals(BuildMonitorSignature(currentMonitors), _lastKnownMonitorSignature, StringComparison.Ordinal))
            {
                // 显示器拓扑 / 分辨率 / DPI 已变化但 MonitorsChanged 尚未处理：系统可能正在自动搬移图标，忽略本次事件
                return;
            }

            await _gate.WaitAsync();
            try
            {
                if (_disposed)
                {
                    return;
                }

                switch (e.Kind)
                {
                    case DesktopChangeKind.Removed when !string.IsNullOrWhiteSpace(e.FilePath):
                        await _itemService.RemoveFromGroupAsync(e.FilePath!);
                        break;

                    case DesktopChangeKind.Renamed
                        when !string.IsNullOrWhiteSpace(e.OldFilePath) && !string.IsNullOrWhiteSpace(e.FilePath):
                    {
                        var icons = await _iconHost.GetIconsAsync();
                        var displayName = icons.FirstOrDefault(icon =>
                            string.Equals(icon.Key, e.FilePath, StringComparison.OrdinalIgnoreCase))?.DisplayName;
                        if (string.IsNullOrWhiteSpace(displayName))
                        {
                            if (e.FilePath!.StartsWith(DesktopIconInfo.VirtualKeyPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                // 虚拟图标没有文件系统路径，不能用 Path.GetFileName 推导显示名（会得到 shell:XXXX 乱码）：
                                // 沿用原显示名；若原归属记录已不存在则跳过本次同步
                                var existing = await _itemService.GetByFilePathAsync(e.OldFilePath!);
                                if (existing is null)
                                {
                                    break;
                                }

                                displayName = existing.DisplayName;
                            }
                            else
                            {
                                displayName = Path.GetFileName(e.FilePath!);
                            }
                        }

                        await _itemService.SyncRenamedAsync(e.OldFilePath!, e.FilePath!, displayName ?? string.Empty);
                        break;
                    }

                    case DesktopChangeKind.Moved when !string.IsNullOrWhiteSpace(e.FilePath):
                    {
                        var icons = await _iconHost.GetIconsAsync();
                        await HandleMovedIconCoreAsync(e.FilePath!, icons);
                        break;
                    }
                }
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("处理桌面图标变化失败", ex);
        }
    }

    private async Task HandleMovedIconCoreAsync(string iconKey, IReadOnlyList<DesktopIconInfo> icons)
    {
        if (!_groupsVisible)
        {
            // M3-1：隐藏全部分组时面板不可见，用户只是在自由区整理图标，不应触发任何归属变更或图标移动
            return;
        }

        var icon = icons.FirstOrDefault(item =>
            string.Equals(item.Key, iconKey, StringComparison.OrdinalIgnoreCase));
        if (icon is null)
        {
            return;
        }

        var groups = await _groupService.GetGroupsAsync();
        // 仅同显示器上的分组参与命中；面板后创建者在 Z 序上方：按 SortOrder 降序作为从上到下的命中顺序
        var topToBottom = groups
            .Where(group => string.Equals(group.MonitorId, icon.MonitorId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(group => group.SortOrder)
            .ToList();
        var center = new PixelPoint(icon.X + icon.Width / 2, icon.Y + icon.Height / 2);
        var targetGroup = GroupHitTester.FindTargetGroup(topToBottom, center);
        var existing = await _itemService.GetByFilePathAsync(iconKey);

        if (targetGroup is null)
        {
            if (existing is not null)
            {
                await _itemService.RemoveFromGroupAsync(iconKey);
                _logger?.Info($"图标移出分组：{icon.DisplayName}");
            }

            return;
        }

        var isNewAssignment = existing is null || !string.Equals(existing.GroupId, targetGroup.Id, StringComparison.Ordinal);
        if (isNewAssignment)
        {
            await _itemService.AssignToGroupAsync(iconKey, icon.DisplayName, targetGroup.Id);
            _logger?.Info($"图标归入分组 {targetGroup.Name}：{icon.DisplayName}");
        }

        var groupItems = await _itemService.GetByGroupAsync(targetGroup.Id);
        var iconMap = BuildIconMap(icons);
        var orderedPaths = GroupIconGridLayout.SortPathsByPosition(
            groupItems.Select(item =>
            {
                iconMap.TryGetValue(item.FilePath, out var groupIcon);
                return (item.FilePath, X: groupIcon?.X ?? int.MaxValue, Y: groupIcon?.Y ?? int.MaxValue);
            }));
        await _itemService.ReorderGroupAsync(targetGroup.Id, orderedPaths);
        await ArrangeGroupIconsCoreAsync(targetGroup, icons, allowAutoGrow: isNewAssignment);
    }

    private async Task ArrangeGroupIconsCoreAsync(
        DesktopGroup group,
        IReadOnlyList<DesktopIconInfo> icons,
        CancellationToken cancellationToken = default,
        bool allowAutoGrow = false,
        bool isLivePreview = false)
    {
        if (!_groupsVisible || group.IsCollapsed)
        {
            return;
        }

        var items = await _itemService.GetByGroupAsync(group.Id, cancellationToken);
        var iconMap = BuildIconMap(icons);
        var orderedItems = items
            .Where(item => iconMap.ContainsKey(item.FilePath))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (orderedItems.Count == 0)
        {
            return;
        }

        var monitors = _monitorService.GetMonitors();
        var monitor = monitors.FirstOrDefault(item =>
                          string.Equals(item.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
                      ?? monitors.FirstOrDefault();
        var dpiScale = monitor?.DpiScale ?? 1.0;
        if (dpiScale <= 0)
        {
            dpiScale = 1.0;
        }

        var referenceIcon = orderedItems.Select(item => iconMap[item.FilePath]).FirstOrDefault();
        var titleHeight = (int)Math.Round(GroupGridMetrics.TitleBarHeight * dpiScale);
        var padding = (int)Math.Round(GroupGridMetrics.ContentPadding * dpiScale);

        // 以桌面上现有图标的原生网格位置作为晶格基准：取图标坐标对单元格间距取模，得到稳定的网格原点
        // （拖动分组实时跟随期间组内图标全部移动时，原点也不会随最左 / 最上图标漂移）
        var monitorIcons = icons
            .Where(icon => string.Equals(icon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var (cellWidth, cellHeight) = ResolveCellSize(monitors, monitor, monitorIcons, referenceIcon);
        var latticeOriginX = ComputeLatticeOrigin(monitorIcons.Select(icon => icon.X), cellWidth);
        var latticeOriginY = ComputeLatticeOrigin(monitorIcons.Select(icon => icon.Y), cellHeight);

        var groupKeys = orderedItems.Select(item => item.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var occupied = new HashSet<(int X, int Y)>();
        foreach (var icon in icons)
        {
            // 含未归入本组的系统虚拟图标（此电脑 / 回收站 / 控制面板等）：它们同样占用桌面网格槽位
            var isGroupOwned = !string.IsNullOrWhiteSpace(icon.Key) && groupKeys.Contains(icon.Key);
            if (!isGroupOwned && string.Equals(icon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
            {
                occupied.Add((icon.X, icon.Y));
            }
        }

        var freeSlots = ComputeFreeSlots(
            group,
            titleHeight,
            padding,
            latticeOriginX,
            latticeOriginY,
            cellWidth,
            cellHeight,
            occupied);

        if (freeSlots.Count < orderedItems.Count && allowAutoGrow && monitor is not null)
        {
            // 内容区槽位不足以容纳全部组内图标（如高 DPI 下图标单元格较大、默认面板尺寸只能排下部分图标）：
            // 自动扩展面板并在必要时平移，保证所有图标都落入分组框内，同时不与其他分组重叠、不越出工作区。
            var otherGroups = (await _groupService.GetGroupsAsync(cancellationToken))
                .Where(other => !string.Equals(other.Id, group.Id, StringComparison.Ordinal) &&
                                string.Equals(other.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
                .Select(other => new PixelRect(other.X, other.Y, other.Width, other.Height))
                .ToList();
            var currentBounds = new PixelRect(group.X, group.Y, group.Width, group.Height);
            var expanded = GroupAutoFitLayout.FindBounds(
                monitor,
                currentBounds,
                otherGroups,
                latticeOriginX,
                latticeOriginY,
                cellWidth,
                cellHeight,
                occupied,
                orderedItems.Count);
            if (expanded is PixelRect newBounds && newBounds != currentBounds)
            {
                await _groupService.UpdatePlacementAsync(group.Id, group.MonitorId, newBounds, cancellationToken);
                group = (await _groupService.GetGroupsAsync(cancellationToken))
                            .FirstOrDefault(item => string.Equals(item.Id, group.Id, StringComparison.Ordinal))
                        ?? group;
                if (_groupsVisible)
                {
                    await _panelHost.UpdatePanelAsync(ToPanelDescriptor(group), cancellationToken);
                }

                _logger?.Info(
                    $"分组 {group.Name} 内容区不足，已自动扩展为 ({group.X},{group.Y}) {group.Width}×{group.Height} 以容纳 {orderedItems.Count} 个图标");
                freeSlots = ComputeFreeSlots(
                    group,
                    titleHeight,
                    padding,
                    latticeOriginX,
                    latticeOriginY,
                    cellWidth,
                    cellHeight,
                    occupied);
            }
        }

        var arrangeCount = Math.Min(orderedItems.Count, freeSlots.Count);
        if (arrangeCount < orderedItems.Count && !isLivePreview)
        {
            _logger?.Warn($"分组 {group.Name} 内容区可用网格不足（需要 {orderedItems.Count}，可用 {freeSlots.Count}），仅排布前 {arrangeCount} 个图标");
        }

        // 批量移动（拖动实时跟随与最终排布共用）：跳过已经处于目标槽位的图标，减少无效 Shell 调用
        var moves = new List<DesktopIconMove>(arrangeCount);
        for (int index = 0; index < arrangeCount; index++)
        {
            var target = freeSlots[index];
            var itemKey = orderedItems[index].FilePath;
            if (iconMap.TryGetValue(itemKey, out var currentIcon) &&
                string.Equals(currentIcon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase) &&
                currentIcon.X == target.X &&
                currentIcon.Y == target.Y)
            {
                continue;
            }

            moves.Add(new DesktopIconMove(itemKey, target));
        }

        if (moves.Count > 0)
        {
            await _iconHost.SetIconPositionsAsync(group.MonitorId, moves, cancellationToken);
            if (monitorIcons.Count == 0)
            {
                // 目标显示器原本没有图标（如跨屏迁移 / 恢复到刚接入的显示器）：无法从现有图标推导晶格原点，
                // Shell 会把图标吸附到真实网格；重新读取一次实际位置，用真实原点校正槽位。
                var refreshed = await _iconHost.GetIconsAsync(cancellationToken);
                var refreshedOnMonitor = refreshed
                    .Where(icon => string.Equals(icon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (refreshedOnMonitor.Count > 0)
                {
                    var originX = ComputeLatticeOrigin(refreshedOnMonitor.Select(icon => icon.X), cellWidth);
                    var originY = ComputeLatticeOrigin(refreshedOnMonitor.Select(icon => icon.Y), cellHeight);
                    var refreshedMap = BuildIconMap(refreshed);
                    var refreshedOccupied = new HashSet<(int X, int Y)>();
                    foreach (var icon in refreshed)
                    {
                        if (string.Equals(icon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase) &&
                            !groupKeys.Contains(icon.Key))
                        {
                            refreshedOccupied.Add((icon.X, icon.Y));
                        }
                    }

                    var correctedSlots = ComputeFreeSlots(
                        group,
                        titleHeight,
                        padding,
                        originX,
                        originY,
                        cellWidth,
                        cellHeight,
                        refreshedOccupied);
                    var correctionCount = Math.Min(orderedItems.Count, correctedSlots.Count);
                    var corrections = new List<DesktopIconMove>(correctionCount);
                    for (int index = 0; index < correctionCount; index++)
                    {
                        var target = correctedSlots[index];
                        var itemKey = orderedItems[index].FilePath;
                        if (refreshedMap.TryGetValue(itemKey, out var currentIcon) &&
                            string.Equals(currentIcon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase) &&
                            currentIcon.X == target.X &&
                            currentIcon.Y == target.Y)
                        {
                            continue;
                        }

                        corrections.Add(new DesktopIconMove(itemKey, target));
                    }

                    if (corrections.Count > 0)
                    {
                        await _iconHost.SetIconPositionsAsync(group.MonitorId, corrections, cancellationToken);
                    }
                }
            }
        }
    }

    private static List<PixelPoint> ComputeFreeSlots(
        DesktopGroup group,
        int titleHeight,
        int padding,
        int latticeOriginX,
        int latticeOriginY,
        int cellWidth,
        int cellHeight,
        IReadOnlySet<(int X, int Y)> occupied)
    {
        var contentLeft = group.X + padding;
        var contentTop = group.Y + titleHeight + padding;
        var contentRight = group.X + group.Width - padding;
        var contentBottom = group.Y + group.Height - padding;
        var startColumn = (int)Math.Ceiling((contentLeft - latticeOriginX) / (double)cellWidth);
        var startRow = (int)Math.Ceiling((contentTop - latticeOriginY) / (double)cellHeight);
        var baseX = latticeOriginX + startColumn * cellWidth;
        var baseY = latticeOriginY + startRow * cellHeight;
        var columns = Math.Max(1, (contentRight - baseX + 1) / cellWidth);
        var rows = Math.Max(1, (contentBottom - baseY + 1) / cellHeight);

        var freeSlots = new List<PixelPoint>();
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                var x = baseX + column * cellWidth;
                var y = baseY + row * cellHeight;
                if (x + cellWidth > contentRight + cellWidth / 2 || y + cellHeight > contentBottom + cellHeight / 2)
                {
                    continue;
                }

                if (!occupied.Contains((x, y)))
                {
                    freeSlots.Add(new PixelPoint(x, y));
                }
            }
        }

        return freeSlots;
    }

    /// <summary>
    /// D-9：折叠分组时按 SortOrder 将组内图标依次移回所属显示器工作区的空闲网格槽位，
    /// 槽位排除其他图标已占用的位置与各分组面板区域（冲突时优先保留用户位置），归属记录保持不变。
    /// </summary>
    private async Task ReleaseGroupIconsToFreeAreaCoreAsync(
        DesktopGroup group,
        CancellationToken cancellationToken,
        bool excludePanels = true)
    {
        var icons = await _iconHost.GetIconsAsync(cancellationToken);
        if (icons.Count == 0)
        {
            return;
        }

        var items = await _itemService.GetByGroupAsync(group.Id, cancellationToken);
        var iconMap = BuildIconMap(icons);
        var orderedItems = items
            .Where(item => iconMap.ContainsKey(item.FilePath))
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (orderedItems.Count == 0)
        {
            return;
        }

        var monitors = _monitorService.GetMonitors();
        var monitor = monitors.FirstOrDefault(item =>
                          string.Equals(item.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
                      ?? monitors.FirstOrDefault();
        if (monitor is null)
        {
            return;
        }

        var dpiScale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
        var referenceIcon = orderedItems.Select(item => iconMap[item.FilePath]).FirstOrDefault();

        var monitorIcons = icons
            .Where(icon => string.Equals(icon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var (cellWidth, cellHeight) = ResolveCellSize(monitors, monitor, monitorIcons, referenceIcon);
        var latticeOriginX = ComputeLatticeOrigin(monitorIcons.Select(icon => icon.X), cellWidth);
        var latticeOriginY = ComputeLatticeOrigin(monitorIcons.Select(icon => icon.Y), cellHeight);

        var groupKeys = orderedItems.Select(item => item.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var occupied = new HashSet<(int X, int Y)>();
        foreach (var icon in monitorIcons)
        {
            // 含未归入本组的系统虚拟图标（此电脑 / 回收站 / 控制面板等）：它们同样占用桌面网格槽位
            var isGroupOwned = !string.IsNullOrWhiteSpace(icon.Key) && groupKeys.Contains(icon.Key);
            if (!isGroupOwned)
            {
                occupied.Add((icon.X, icon.Y));
            }
        }

        // 避开所有分组面板区域（其他分组使用完整显示区域，本组使用折叠后的标题栏区域），避免释放的图标落入分组面板下方
        var excludedRects = new List<PixelRect>();
        var titleHeightPx = (int)Math.Round(GroupGridMetrics.TitleBarHeight * dpiScale);
        if (excludePanels)
        {
            var groups = await _groupService.GetGroupsAsync(cancellationToken);
            foreach (var other in groups)
            {
                if (!string.Equals(other.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.Equals(other.Id, group.Id, StringComparison.Ordinal))
                {
                    excludedRects.Add(new PixelRect(other.X, other.Y, other.Width, titleHeightPx));
                }
                else
                {
                    excludedRects.Add(new PixelRect(
                        other.X,
                        other.Y,
                        other.Width,
                        other.IsCollapsed ? titleHeightPx : other.Height));
                }
            }
        }

        var slots = DesktopFreeSlotFinder.FindSlots(
            monitor,
            latticeOriginX,
            latticeOriginY,
            cellWidth,
            cellHeight,
            occupied,
            excludedRects,
            orderedItems.Count);

        var moveCount = Math.Min(slots.Count, orderedItems.Count);
        var moves = new List<DesktopIconMove>(moveCount);
        for (int index = 0; index < moveCount; index++)
        {
            var target = slots[index];
            var itemKey = orderedItems[index].FilePath;
            if (iconMap.TryGetValue(itemKey, out var currentIcon) &&
                string.Equals(currentIcon.MonitorId, group.MonitorId, StringComparison.OrdinalIgnoreCase) &&
                currentIcon.X == target.X &&
                currentIcon.Y == target.Y)
            {
                continue;
            }

            moves.Add(new DesktopIconMove(itemKey, target));
        }

        if (moves.Count > 0)
        {
            await _iconHost.SetIconPositionsAsync(group.MonitorId, moves, cancellationToken);
        }

        if (moveCount < orderedItems.Count)
        {
            _logger?.Warn($"折叠分组 {group.Name} 时自由区空槽不足（需要 {orderedItems.Count}，可用 {moveCount}）");
        }
    }

    /// <summary>
    /// 解析目标显示器上的原生图标单元格尺寸：优先使用该显示器上已有图标的间距；
    /// 若该显示器暂无图标（如跨屏迁移 / 恢复到刚接入的显示器），按显示器 DPI 比例换算参考图标的间距。
    /// </summary>
    private static (int Width, int Height) ResolveCellSize(
        IReadOnlyList<MonitorDescriptor> monitors,
        MonitorDescriptor? monitor,
        IReadOnlyList<DesktopIconInfo> monitorIcons,
        DesktopIconInfo? referenceIcon)
    {
        if (monitorIcons.Count > 0 && monitorIcons[0].Width > 0 && monitorIcons[0].Height > 0)
        {
            return (monitorIcons[0].Width, monitorIcons[0].Height);
        }

        var baseWidth = referenceIcon?.Width > 0 ? referenceIcon.Width : 115;
        var baseHeight = referenceIcon?.Height > 0 ? referenceIcon.Height : 117;
        if (referenceIcon is null || monitor is null)
        {
            return (baseWidth, baseHeight);
        }

        var sourceMonitor = monitors.FirstOrDefault(item =>
            string.Equals(item.MonitorId, referenceIcon.MonitorId, StringComparison.OrdinalIgnoreCase));
        var sourceScale = sourceMonitor?.DpiScale > 0 ? sourceMonitor.DpiScale : 1.0;
        var targetScale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
        if (Math.Abs(targetScale - sourceScale) < 0.001)
        {
            return (baseWidth, baseHeight);
        }

        return (
            Math.Max(1, (int)Math.Round(baseWidth * targetScale / sourceScale)),
            Math.Max(1, (int)Math.Round(baseHeight * targetScale / sourceScale)));
    }

    private static string BuildMonitorSignature(IReadOnlyList<MonitorDescriptor> monitors)
    {
        if (monitors.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(
            ";",
            monitors
                .OrderBy(monitor => monitor.MonitorId, StringComparer.OrdinalIgnoreCase)
                .Select(monitor =>
                    $"{monitor.MonitorId}|{monitor.Bounds.X},{monitor.Bounds.Y},{monitor.Bounds.Width},{monitor.Bounds.Height}" +
                    $"|{monitor.WorkArea.X},{monitor.WorkArea.Y},{monitor.WorkArea.Width},{monitor.WorkArea.Height}" +
                    $"|{monitor.DpiScale.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}|{monitor.IsPrimary}"));
    }

    private static int ComputeLatticeOrigin(IEnumerable<int> positions, int cellSize)
    {
        if (cellSize <= 0)
        {
            return 0;
        }

        foreach (var position in positions)
        {
            var remainder = position % cellSize;
            return remainder < 0 ? remainder + cellSize : remainder;
        }

        return 0;
    }

    private static Dictionary<string, DesktopIconInfo> BuildIconMap(IReadOnlyList<DesktopIconInfo> icons)
    {
        var map = new Dictionary<string, DesktopIconInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in icons)
        {
            if (!string.IsNullOrWhiteSpace(icon.Key))
            {
                map[icon.Key] = icon;
            }
        }

        return map;
    }

    private static DesktopGroupPanel ToPanelDescriptor(DesktopGroup group) =>
        new(
            group.Id,
            group.Name,
            group.MonitorId,
            group.X,
            group.Y,
            group.Width,
            group.Height,
            group.BackgroundColor,
            group.Opacity,
            group.IsCollapsed,
            group.IsLocked);
}
