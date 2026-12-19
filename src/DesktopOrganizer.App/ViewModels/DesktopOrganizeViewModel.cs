using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Desktop.DesktopItems;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>「桌面整理」页 ViewModel（M3.1 分组生命周期、M3.5 隐藏 / 显示全部分组、M3.6 自动整理入口）。</summary>
public partial class DesktopOrganizeViewModel : ObservableObject
{
    private readonly IDesktopGroupService _groupService;
    private readonly IDesktopItemService _itemService;
    private readonly IMonitorService _monitorService;
    private readonly DesktopLayoutCoordinator _coordinator;
    private readonly IAppSettingsService _settingsService;
    private readonly IAutoOrganizeService _autoOrganizeService;

    public string Title => "桌面整理";

    public string Description => "管理桌面分组：创建、重命名、删除、锁定、折叠、显示与自动整理。";

    public ObservableCollection<DesktopGroupRowViewModel> Groups { get; } = new();

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _groupsVisible = true;

    public string VisibilityToggleText => GroupsVisible ? "隐藏全部分组" : "显示全部分组";

    /// <summary>由 UI 层注入：请求输入分组名称（标题、初始名称 → 输入结果；取消返回 null）。</summary>
    public Func<string, string, string?>? RequestGroupName { get; set; }

    /// <summary>由 UI 层注入：删除分组二次确认。</summary>
    public Func<string, bool>? ConfirmDelete { get; set; }

    /// <summary>由 UI 层注入：展示自动整理预览窗口并等待用户确认（确认返回 true）。</summary>
    public Func<AutoOrganizePreview, bool>? ConfirmAutoOrganize { get; set; }

    public DesktopOrganizeViewModel(
        IDesktopGroupService groupService,
        IDesktopItemService itemService,
        IMonitorService monitorService,
        DesktopLayoutCoordinator coordinator,
        IAppSettingsService settingsService,
        IAutoOrganizeService autoOrganizeService)
    {
        _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
        _itemService = itemService ?? throw new ArgumentNullException(nameof(itemService));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _autoOrganizeService = autoOrganizeService ?? throw new ArgumentNullException(nameof(autoOrganizeService));
        _coordinator.GroupsChanged += OnGroupsChanged;
    }

    partial void OnGroupsVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(VisibilityToggleText));
    }

    /// <summary>重新加载分组列表、各组图标数量与全局可见状态。</summary>
    public async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var preferences = await _settingsService.LoadAsync();
            GroupsVisible = preferences.GroupsVisible;
            var groups = await _groupService.GetGroupsAsync();
            var items = await _itemService.GetAllAsync();
            var counts = items
                .GroupBy(item => item.GroupId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

            Groups.Clear();
            foreach (var group in groups)
            {
                Groups.Add(new DesktopGroupRowViewModel(
                    group,
                    counts.TryGetValue(group.Id, out var count) ? count : 0,
                    GroupsVisible));
            }

            IsEmpty = Groups.Count == 0;
            StatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载分组失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CreateGroupAsync()
    {
        var input = RequestGroupName?.Invoke("新建分组", string.Empty);
        if (string.IsNullOrWhiteSpace(input))
        {
            return;
        }

        try
        {
            var monitor = _monitorService.GetPrimaryMonitor();
            var groups = await _groupService.GetGroupsAsync();
            // M3-3：优先默认布局下一位置，若与已有分组重叠则寻找其他不重叠空位
            var existingRects = groups
                .Where(group => string.Equals(group.MonitorId, monitor.MonitorId, StringComparison.OrdinalIgnoreCase))
                .Select(group => new PixelRect(group.X, group.Y, group.Width, group.Height))
                .ToList();
            var bounds = DefaultGroupInitializer.FindNonOverlappingBounds(monitor, existingRects.Count, existingRects);
            await _coordinator.CreateGroupAsync(input.Trim(), monitor.MonitorId, bounds);
        }
        catch (Exception ex)
        {
            StatusMessage = $"新建分组失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RenameGroupAsync(DesktopGroupRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        var input = RequestGroupName?.Invoke("重命名分组", row.Name);
        if (input is null)
        {
            return;
        }

        var newName = input.Trim();
        if (newName.Length == 0 || string.Equals(newName, row.Name, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            await _coordinator.RenameGroupAsync(row.Group.Id, newName);
        }
        catch (Exception ex)
        {
            StatusMessage = $"重命名失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteGroupAsync(DesktopGroupRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        if (ConfirmDelete?.Invoke(row.Name) != true)
        {
            return;
        }

        try
        {
            await _coordinator.DeleteGroupAsync(row.Group.Id);
        }
        catch (Exception ex)
        {
            StatusMessage = $"删除分组失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ToggleLockAsync(DesktopGroupRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        try
        {
            await _coordinator.SetLockedAsync(row.Group.Id, !row.Group.IsLocked);
        }
        catch (Exception ex)
        {
            StatusMessage = $"切换锁定状态失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ToggleCollapseAsync(DesktopGroupRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        try
        {
            await _coordinator.SetCollapsedAsync(row.Group.Id, !row.Group.IsCollapsed);
        }
        catch (Exception ex)
        {
            StatusMessage = $"切换折叠状态失败：{ex.Message}";
        }
    }

    /// <summary>M3.5 一键隐藏 / 显示全部分组。</summary>
    [RelayCommand]
    private async Task ToggleGroupsVisibilityAsync()
    {
        try
        {
            await _coordinator.SetAllGroupsVisibleAsync(!GroupsVisible);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"切换分组显示状态失败：{ex.Message}";
        }
    }

    /// <summary>M3.6 自动整理：先预览，用户确认后执行（两段式，取消无副作用）。</summary>
    [RelayCommand]
    private async Task AutoOrganizeAsync()
    {
        try
        {
            var preview = await _autoOrganizeService.PreviewAsync();
            if (preview.Categories.Count == 0)
            {
                StatusMessage = "当前没有未分组的桌面项目，无需自动整理。";
                return;
            }

            if (ConfirmAutoOrganize?.Invoke(preview) != true)
            {
                return;
            }

            await _autoOrganizeService.ApplyAsync(preview);

            // M3-2：只刷新本次归类涉及的目标分组面板与排布，避免全量重载导致无关分组图标跳动
            var targetNames = preview.Categories
                .Select(category => string.IsNullOrWhiteSpace(category.TargetGroupName)
                    ? DesktopItemClassifier.GetTargetGroupName(category.Category)
                    : category.TargetGroupName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var affectedGroupIds = (await _groupService.GetGroupsAsync())
                .Where(group => targetNames.Contains(group.Name))
                .Select(group => group.Id)
                .ToList();
            await _coordinator.RefreshGroupsAfterExternalChangeAsync(affectedGroupIds);

            await RefreshAsync();
            StatusMessage = "自动整理已完成（仅更新归属与图标位置，未移动源文件）。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"自动整理失败：{ex.Message}";
        }
    }

    private void OnGroupsChanged(object? sender, EventArgs e) => _ = RefreshAsync();
}

/// <summary>「桌面整理」页分组列表行视图模型（只读快照，数据变化后整表刷新）。</summary>
public sealed class DesktopGroupRowViewModel
{
    public DesktopGroupRowViewModel(DesktopGroup group, int iconCount, bool groupsVisible)
    {
        Group = group;
        IconCount = iconCount;
        GroupsVisible = groupsVisible;
    }

    public DesktopGroup Group { get; }

    public bool GroupsVisible { get; }

    public string Name => Group.Name;

    public int IconCount { get; }

    public string IconCountText => $"{IconCount} 个图标";

    public string StateText =>
        $"{(GroupsVisible ? "可见" : "已隐藏")} · {(Group.IsCollapsed ? "已折叠" : "已展开")} · {(Group.IsLocked ? "已锁定" : "未锁定")}";

    public string CollapseActionText => Group.IsCollapsed ? "展开" : "折叠";

    public string LockActionText => Group.IsLocked ? "解锁" : "锁定";

    public string PositionText => $"位置 ({Group.X}, {Group.Y}) · 尺寸 {Group.Width} × {Group.Height}";
}
