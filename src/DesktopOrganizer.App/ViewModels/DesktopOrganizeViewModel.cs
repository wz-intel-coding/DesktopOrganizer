using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Desktop.DesktopItems;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>「桌面整理」页 ViewModel（M3.1：分组列表与分组生命周期操作）。</summary>
public partial class DesktopOrganizeViewModel : ObservableObject
{
    private readonly IDesktopGroupService _groupService;
    private readonly IDesktopItemService _itemService;
    private readonly IMonitorService _monitorService;
    private readonly DesktopLayoutCoordinator _coordinator;

    public string Title => "桌面整理";

    public string Description => "管理桌面分组：创建、重命名、删除、锁定、折叠与图标归类。";

    public ObservableCollection<DesktopGroupRowViewModel> Groups { get; } = new();

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>由 UI 层注入：请求输入分组名称（标题、初始名称 → 输入结果；取消返回 null）。</summary>
    public Func<string, string, string?>? RequestGroupName { get; set; }

    /// <summary>由 UI 层注入：删除分组二次确认。</summary>
    public Func<string, bool>? ConfirmDelete { get; set; }

    public DesktopOrganizeViewModel(
        IDesktopGroupService groupService,
        IDesktopItemService itemService,
        IMonitorService monitorService,
        DesktopLayoutCoordinator coordinator)
    {
        _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
        _itemService = itemService ?? throw new ArgumentNullException(nameof(itemService));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _coordinator.GroupsChanged += OnGroupsChanged;
    }

    /// <summary>重新加载分组列表与各组图标数量。</summary>
    public async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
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
                    counts.TryGetValue(group.Id, out var count) ? count : 0));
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
            // 复用默认布局算法：取「已有数量 + 1」布局的最后一个位置作为新分组落点
            var bounds = DefaultGroupInitializer.ComputeDefaultBounds(monitor, groups.Count + 1)[^1];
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

    private void OnGroupsChanged(object? sender, EventArgs e) => _ = RefreshAsync();
}

/// <summary>「桌面整理」页分组列表行视图模型（只读快照，数据变化后整表刷新）。</summary>
public sealed class DesktopGroupRowViewModel
{
    public DesktopGroupRowViewModel(DesktopGroup group, int iconCount)
    {
        Group = group;
        IconCount = iconCount;
    }

    public DesktopGroup Group { get; }

    public string Name => Group.Name;

    public int IconCount { get; }

    public string IconCountText => $"{IconCount} 个图标";

    public string StateText =>
        $"{(Group.IsCollapsed ? "已折叠" : "已展开")} · {(Group.IsLocked ? "已锁定" : "未锁定")}";

    public string CollapseActionText => Group.IsCollapsed ? "展开" : "折叠";

    public string LockActionText => Group.IsLocked ? "解锁" : "锁定";

    public string PositionText => $"位置 ({Group.X}, {Group.Y}) · 尺寸 {Group.Width} × {Group.Height}";
}
