using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Desktop.DesktopItems;

namespace Desktop.Tests;

public sealed class DesktopLayoutCoordinatorTests
{
    private const string MonitorId = @"\\.\DISPLAY1";

    [Fact]
    public async Task Initialize_ShowsPanels_AndArrangesOnlyExpandedGroups()
    {
        using var harness = new CoordinatorHarness();
        var expanded = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        var collapsed = harness.AddGroup("g2", "工作文件", 1250, 300, 600, 420, collapsed: true, sortOrder: 1);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        harness.AddIcon(@"C:\D\b.txt", 150, 119);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", expanded.Id);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\b.txt", "b.txt", collapsed.Id);

        await harness.Coordinator.InitializeAsync();

        Assert.Equal(2, harness.PanelHost.Panels.Count);
        Assert.False(harness.PanelHost.Panels[expanded.Id].IsCollapsed);
        Assert.True(harness.PanelHost.Panels[collapsed.Id].IsCollapsed);

        // 展开分组图标排入内容区原生网格槽位（晶格原点 35,2；首个空槽 1300,704）
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        // 折叠分组图标保持在原自由区位置
        Assert.Equal((150, 119), harness.IconHost.GetPosition(@"C:\D\b.txt"));
    }

    [Fact]
    public async Task Arrange_AvoidsCellsOccupiedByUngroupedIcons()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\ungrouped.txt", 1300, 704);
        harness.AddIcon(@"C:\D\grouped.txt", 35, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\grouped.txt", "grouped.txt", group.Id);

        await harness.Coordinator.InitializeAsync();

        // 首个槽位被未分组图标占用，分组图标顺延到下一个空槽
        Assert.Equal((1415, 704), harness.IconHost.GetPosition(@"C:\D\grouped.txt"));
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\ungrouped.txt"));
    }

    [Fact]
    public async Task MovedIconIntoAndOutOfGroup_AssignsThenRemoves()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\drag.txt", 35, 2);
        await harness.Coordinator.InitializeAsync();

        // 用户把图标拖进分组内容区网格槽位 (1415,704)
        harness.IconHost.SimulateUserMove(@"C:\D\drag.txt", 1415, 704);

        await WaitUntilAsync(async () =>
            (await harness.ItemService.GetByFilePathAsync(@"C:\D\drag.txt"))?.GroupId == group.Id);
        Assert.Equal(group.Id, (await harness.ItemService.GetByFilePathAsync(@"C:\D\drag.txt"))!.GroupId);
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\drag.txt"));

        // 用户把图标拖出分组内容区
        harness.IconHost.SimulateUserMove(@"C:\D\drag.txt", 2200, 900);

        await WaitUntilAsync(async () => await harness.ItemService.GetByFilePathAsync(@"C:\D\drag.txt") is null);
        Assert.Null(await harness.ItemService.GetByFilePathAsync(@"C:\D\drag.txt"));
    }

    [Fact]
    public async Task RenamedAndRemovedEvents_SyncTrackedItems()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\old.txt", 1300, 704);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\old.txt", "old.txt", group.Id);
        await harness.Coordinator.InitializeAsync();

        harness.IconHost.SimulateRename(@"C:\D\old.txt", @"C:\D\new.txt", "new.txt");
        await WaitUntilAsync(async () => await harness.ItemService.GetByFilePathAsync(@"C:\D\new.txt") is not null);
        var renamed = await harness.ItemService.GetByFilePathAsync(@"C:\D\new.txt");
        Assert.NotNull(renamed);
        Assert.Equal("new.txt", renamed.DisplayName);
        Assert.Equal(group.Id, renamed.GroupId);

        harness.IconHost.SimulateRemove(@"C:\D\new.txt");
        await WaitUntilAsync(async () => await harness.ItemService.GetByFilePathAsync(@"C:\D\new.txt") is null);
    }

    [Fact]
    public async Task Reload_WithEmptyIconSnapshot_DoesNotDeleteTrackedItems()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 1300, 704);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        harness.IconHost.Icons.Clear(); // 模拟 Explorer 重启中间态 Shell 不可用

        await harness.Coordinator.InitializeAsync();

        Assert.NotNull(await harness.ItemService.GetByFilePathAsync(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task GroupLifecycleActions_UpdatePanelsAndPersist()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.Coordinator.InitializeAsync();

        await harness.Coordinator.RenameGroupAsync(group.Id, "  我的软件 ");
        Assert.Equal("我的软件", harness.PanelHost.Panels[group.Id].Name);
        Assert.Equal("我的软件", (await harness.GroupRepository.GetByIdAsync(group.Id))!.Name);

        await harness.Coordinator.SetLockedAsync(group.Id, true);
        Assert.True(harness.PanelHost.Panels[group.Id].IsLocked);
        Assert.True((await harness.GroupRepository.GetByIdAsync(group.Id))!.IsLocked);

        await harness.Coordinator.SetAppearanceAsync(group.Id, "#243447");
        Assert.Equal("#243447", harness.PanelHost.Panels[group.Id].BackgroundColor);
        Assert.Equal(0.60, (await harness.GroupRepository.GetByIdAsync(group.Id))!.Opacity, 3);

        await harness.Coordinator.SetCollapsedAsync(group.Id, true);
        Assert.True(harness.PanelHost.Panels[group.Id].IsCollapsed);
        await harness.Coordinator.SetCollapsedAsync(group.Id, false);
        Assert.False(harness.PanelHost.Panels[group.Id].IsCollapsed);
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        await harness.Coordinator.DeleteGroupAsync(group.Id);
        Assert.False(harness.PanelHost.Panels.ContainsKey(group.Id));
        Assert.Null(await harness.GroupRepository.GetByIdAsync(group.Id));
    }

    [Fact]
    public async Task CreateGroup_DuplicateName_RejectedByService()
    {
        using var harness = new CoordinatorHarness();
        harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.Coordinator.InitializeAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Coordinator.CreateGroupAsync(" 常用软件 ", MonitorId, new PixelRect(100, 100, 480, 540)));

        var created = await harness.Coordinator.CreateGroupAsync("新分组", MonitorId, new PixelRect(100, 100, 480, 540));
        Assert.NotNull(created);
        Assert.Equal(2, harness.PanelHost.Panels.Count);
    }

    [Fact]
    public async Task PanelBoundsChanged_SavesPlacementAndRearrangesIcons()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        // 模拟拖动标题栏移动并调整尺寸（M3.2）
        harness.PanelHost.RaiseBoundsChanged(group.Id, MonitorId, new PixelRect(400, 300, 900, 640));

        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null &&
                   saved.X == 400 && saved.Y == 300 && saved.Width == 900 && saved.Height == 640;
        });
        var panel = harness.PanelHost.Panels[group.Id];
        Assert.Equal(new PixelRect(400, 300, 900, 640), new PixelRect(panel.X, panel.Y, panel.Width, panel.Height));
        Assert.Equal((495, 470), harness.IconHost.GetPosition(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task Collapse_MovesGroupIconsToFreeArea_AndExpandRestores()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        harness.AddIcon(@"C:\D\b.txt", 1300, 704); // 用户已有图标占用分组首个网格槽位
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1415, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        await harness.Coordinator.SetCollapsedAsync(group.Id, true);

        // D-9 折叠：面板缩为标题栏，组内图标移回自由区空槽（不覆盖 b.txt 的用户位置），归属记录保留
        Assert.True(harness.PanelHost.Panels[group.Id].IsCollapsed);
        Assert.Equal((35, 2), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\b.txt"));
        var collapsedItem = await harness.ItemService.GetByFilePathAsync(@"C:\D\a.txt");
        Assert.NotNull(collapsedItem);
        Assert.Equal(group.Id, collapsedItem.GroupId);

        // D-9 展开：按归属与 SortOrder 将仍在组内的图标移回内容区（避开 b.txt 占用槽位）
        await harness.Coordinator.SetCollapsedAsync(group.Id, false);
        Assert.False(harness.PanelHost.Panels[group.Id].IsCollapsed);
        Assert.Equal((1415, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        Assert.Equal(group.Id, (await harness.ItemService.GetByFilePathAsync(@"C:\D\a.txt"))!.GroupId);
    }

    [Fact]
    public async Task CollapsedGroupUserMove_KeepsUserPosition_AndRemovesMembership()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.Coordinator.InitializeAsync();

        await harness.Coordinator.SetCollapsedAsync(group.Id, true);
        Assert.NotEqual((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        // D-9：折叠期间用户手动移动图标 → 以用户最后位置为准（不自动拉回）
        harness.IconHost.SimulateUserMove(@"C:\D\a.txt", 600, 900);
        await WaitUntilAsync(async () => await harness.ItemService.GetByFilePathAsync(@"C:\D\a.txt") is null);
        Assert.Equal((600, 900), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        // 展开时不会把已被用户接管的图标拉回分组内容区
        await harness.Coordinator.SetCollapsedAsync(group.Id, false);
        Assert.Equal((600, 900), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        Assert.Null(await harness.ItemService.GetByFilePathAsync(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task MovedIconWithinGroup_ReordersByPosition_AndPersistsSortOrder()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        harness.AddIcon(@"C:\D\b.txt", 150, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\b.txt", "b.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        Assert.Equal((1415, 704), harness.IconHost.GetPosition(@"C:\D\b.txt"));

        // 用户把 a.txt 拖到下一行 → 按最终位置重排：b.txt 在前
        harness.IconHost.SimulateUserMove(@"C:\D\a.txt", 1300, 821);

        await WaitUntilAsync(async () =>
        {
            var items = await harness.ItemService.GetByGroupAsync(group.Id);
            return items.Count == 2 && items[0].FilePath == @"C:\D\b.txt" && items[1].FilePath == @"C:\D\a.txt";
        });
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\b.txt"));
        Assert.Equal((1415, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task SetAllGroupsVisible_HidesPanels_MovesIconsToFreeArea_AndShowRestores()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        Assert.Single(harness.PanelHost.Panels);

        await harness.Coordinator.SetAllGroupsVisibleAsync(false);

        // M3.5 隐藏全部分组：面板隐藏、归属保留、图标移回自由区
        Assert.Empty(harness.PanelHost.Panels);
        Assert.False(harness.Settings.Preferences.GroupsVisible);
        Assert.NotNull(await harness.ItemService.GetByFilePathAsync(@"C:\D\a.txt"));
        Assert.Equal((35, 2), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        // 重启 / Explorer 重建（Reload）时按 groupsVisible=false 保持隐藏，不把图标拉回组内
        await harness.Coordinator.ReloadAndApplyAsync(force: true);
        Assert.Empty(harness.PanelHost.Panels);
        Assert.Equal((35, 2), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        await harness.Coordinator.SetAllGroupsVisibleAsync(true);
        Assert.Single(harness.PanelHost.Panels);
        Assert.True(harness.Settings.Preferences.GroupsVisible);
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task MovedIcon_WhenGroupsHidden_DoesNotChangeMembershipOrMoveIcon()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\free.txt", 35, 2);
        harness.AddIcon(@"C:\D\member.txt", 150, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\member.txt", "member.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        await harness.Coordinator.SetAllGroupsVisibleAsync(false);
        Assert.Equal(group.Id, (await harness.ItemService.GetByFilePathAsync(@"C:\D\member.txt"))!.GroupId);

        // M3-1：隐藏全部分组后，用户把未分组图标拖到原分组区域 → 不应写入归属，也不应自动移动图标
        harness.IconHost.SimulateUserMove(@"C:\D\free.txt", 1400, 800);
        await Task.Delay(50);
        Assert.Null(await harness.ItemService.GetByFilePathAsync(@"C:\D\free.txt"));
        Assert.Equal((1400, 800), harness.IconHost.GetPosition(@"C:\D\free.txt"));

        // 隐藏状态下移动已归属（已释放到自由区）的图标 → 归属保留、位置以用户最后位置为准、不会被拉回内容区
        harness.IconHost.SimulateUserMove(@"C:\D\member.txt", 600, 900);
        await Task.Delay(50);
        var member = await harness.ItemService.GetByFilePathAsync(@"C:\D\member.txt");
        Assert.NotNull(member);
        Assert.Equal(group.Id, member.GroupId);
        Assert.Equal((600, 900), harness.IconHost.GetPosition(@"C:\D\member.txt"));
    }

    [Fact]
    public async Task RefreshGroupsAfterExternalChange_ShowsAndArrangesOnlySpecifiedGroups()
    {
        using var harness = new CoordinatorHarness();
        var existing = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        harness.AddIcon(@"C:\D\b.txt", 150, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", existing.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        // M3-2：模拟外部服务（自动整理）直接创建新分组并写入归属，不经协调器
        var newGroup = await harness.GroupService.CreateGroupAsync("文档", MonitorId, new PixelRect(400, 300, 780, 540));
        await harness.ItemService.AssignToGroupAsync(@"C:\D\b.txt", "b.txt", newGroup.Id);

        await harness.Coordinator.RefreshGroupsAfterExternalChangeAsync(new[] { newGroup.Id });

        Assert.True(harness.PanelHost.Panels.ContainsKey(newGroup.Id));
        Assert.Equal((495, 470), harness.IconHost.GetPosition(@"C:\D\b.txt"));
        // 未受影响分组图标保持原位置（未发生全量重载重排）
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task RefreshGroupsAfterExternalChange_AutoGrowsPanel_ToFitAllIcons()
    {
        using var harness = new CoordinatorHarness();
        // 480×300 面板内容区只能排下 3×1=3 个图标；6 个应用图标需要自动扩展面板才能全部落入分组框
        var group = harness.AddGroup("g1", "应用程序", 1250, 620, 480, 300, collapsed: false, sortOrder: 0);
        for (int i = 0; i < 6; i++)
        {
            var path = $@"C:\D\app{i}.lnk";
            harness.AddIcon(path, 35 + i * 115, 2);
            await harness.ItemService.AssignToGroupAsync(path, $"app{i}.lnk", group.Id);
        }

        await harness.Coordinator.RefreshGroupsAfterExternalChangeAsync(new[] { group.Id });

        var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(saved);
        Assert.Equal(1250, saved.X);
        Assert.Equal(620, saved.Y);
        Assert.Equal(480, saved.Width);
        Assert.True(saved.Height > 300);
        Assert.Equal(saved.Height, harness.PanelHost.Panels[group.Id].Height);

        // 6 个图标全部排入扩展后的 3 列 × 2 行内容区
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\app0.lnk"));
        Assert.Equal((1530, 704), harness.IconHost.GetPosition(@"C:\D\app2.lnk"));
        Assert.Equal((1300, 821), harness.IconHost.GetPosition(@"C:\D\app3.lnk"));
        Assert.Equal((1530, 821), harness.IconHost.GetPosition(@"C:\D\app5.lnk"));
        Assert.DoesNotContain(harness.Logger.Messages, message => message.Contains("内容区可用网格不足"));
    }

    [Fact]
    public async Task PanelBoundsChanged_UserShrink_DoesNotAutoGrowBack()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "应用程序", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        for (int i = 0; i < 6; i++)
        {
            var path = $@"C:\D\app{i}.lnk";
            harness.AddIcon(path, 35 + i * 115, 2);
            await harness.ItemService.AssignToGroupAsync(path, $"app{i}.lnk", group.Id);
        }

        await harness.Coordinator.InitializeAsync();

        // 用户手动把面板缩小时尊重用户尺寸，不自动弹回
        harness.PanelHost.RaiseBoundsChanged(group.Id, MonitorId, new PixelRect(1250, 620, 480, 300));
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.Width == 480 && saved.Height == 300;
        });
        await Task.Delay(50);

        var after = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(after);
        Assert.Equal((480, 300), (after.Width, after.Height));
        Assert.Equal((480, 300), (harness.PanelHost.Panels[group.Id].Width, harness.PanelHost.Panels[group.Id].Height));
    }

    [Fact]
    public async Task VirtualIcon_MovedIntoGroup_IsAssignedAndFollowsGroupMove()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "文件夹", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        harness.AddVirtualIcon("shell:recycle", "回收站", isFolder: true, 150, 2);
        await harness.Coordinator.InitializeAsync();

        // 用户把回收站拖入分组内容区 → 按虚拟图标 Key 写入归属并排入内容区首个空槽
        harness.IconHost.SimulateUserMove("shell:recycle", 1415, 704);
        await WaitUntilAsync(async () =>
            (await harness.ItemService.GetByFilePathAsync("shell:recycle"))?.GroupId == group.Id);
        Assert.Equal((1300, 704), harness.IconHost.GetPosition("shell:recycle"));

        // 拖动分组面板后，回收站跟随移动到新内容区槽位
        harness.PanelHost.RaiseBoundsChanged(group.Id, MonitorId, new PixelRect(400, 300, 900, 640));
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.X == 400 && saved.Y == 300;
        });
        await WaitUntilAsync(() => Task.FromResult(harness.IconHost.GetPosition("shell:recycle") == (495, 470)));
        Assert.Equal((495, 470), harness.IconHost.GetPosition("shell:recycle"));
    }

    [Fact]
    public async Task VirtualIconKey_ReloadReconciliation_KeepsMembership()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "文件夹", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        harness.AddVirtualIcon("shell:recycle", "回收站", isFolder: true, 150, 2);
        await harness.ItemService.AssignToGroupAsync("shell:recycle", "回收站", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1300, 704), harness.IconHost.GetPosition("shell:recycle"));

        // 重启 / Explorer 重建对账：按 Key 匹配虚拟图标，归属保留并重新排布
        await harness.Coordinator.ReloadAndApplyAsync(force: true);

        var item = await harness.ItemService.GetByFilePathAsync("shell:recycle");
        Assert.NotNull(item);
        Assert.Equal(group.Id, item.GroupId);
        Assert.Equal("回收站", item.DisplayName);
        Assert.Equal((1300, 704), harness.IconHost.GetPosition("shell:recycle"));
    }

    [Fact]
    public async Task VirtualIconKey_RemovedEvent_RemovesMembership()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "文件夹", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddVirtualIcon("shell:recycle", "回收站", isFolder: true, 150, 2);
        await harness.ItemService.AssignToGroupAsync("shell:recycle", "回收站", group.Id);
        await harness.Coordinator.InitializeAsync();

        harness.IconHost.SimulateRemove("shell:recycle");

        await WaitUntilAsync(async () => await harness.ItemService.GetByFilePathAsync("shell:recycle") is null);
        Assert.Null(await harness.ItemService.GetByFilePathAsync("shell:recycle"));
    }

    [Fact]
    public async Task VirtualIconRenamedFallback_KeepsDisplayName_WithoutShellKeyGarbage()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "文件夹", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddVirtualIcon("shell:recycle", "回收站", isFolder: true, 150, 2);
        await harness.ItemService.AssignToGroupAsync("shell:recycle", "回收站", group.Id);
        await harness.Coordinator.InitializeAsync();

        // 模拟虚拟图标 Key 变化且新 Key 尚未出现在图标快照中（兜底路径）：显示名沿用原值而非 shell:XXXX
        harness.IconHost.SimulateVirtualKeyRename("shell:recycle", "shell:recycle_v2");

        await WaitUntilAsync(async () => await harness.ItemService.GetByFilePathAsync("shell:recycle_v2") is not null);
        var renamed = await harness.ItemService.GetByFilePathAsync("shell:recycle_v2");
        Assert.NotNull(renamed);
        Assert.Equal("回收站", renamed.DisplayName);
        Assert.Equal(group.Id, renamed.GroupId);
    }

    [Fact]
    public async Task PanelBoundsChanging_PreviewsIconsWithoutPersisting_ThenBoundsChangedPersists()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 1250, 620, 780, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((1300, 704), harness.IconHost.GetPosition(@"C:\D\a.txt"));

        // 拖动过程中：图标实时跟随到新边界对应槽位，但数据库尚未保存新位置
        harness.PanelHost.RaiseBoundsChanging(group.Id, MonitorId, new PixelRect(400, 300, 900, 640));
        await WaitUntilAsync(() => Task.FromResult(harness.IconHost.GetPosition(@"C:\D\a.txt") == (495, 470)));
        var during = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(during);
        Assert.Equal((1250, 620), (during.X, during.Y));

        // 拖动结束：落库最终边界并保持图标位置
        harness.PanelHost.RaiseBoundsChanged(group.Id, MonitorId, new PixelRect(400, 300, 900, 640));
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.X == 400 && saved.Y == 300 && saved.Width == 900 && saved.Height == 640;
        });
        Assert.Equal((495, 470), harness.IconHost.GetPosition(@"C:\D\a.txt"));
    }

    [Fact]
    public async Task ArrangeGroupIcons_UsesPerMonitorCellSize_OnSecondaryMonitorWithDifferentDpi()
    {
        using var harness = new CoordinatorHarness();
        var primary = new MonitorDescriptor(
            MonitorId,
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1528),
            1.5,
            true);
        var secondary = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(2560, 0, 1920, 1080),
            new PixelRect(2560, 0, 1920, 1040),
            1.0,
            false);
        harness.MonitorService.SetMonitors(primary, secondary);

        var group = harness.AddGroup("g1", "常用软件", 200, 100, 480, 540, collapsed: false, sortOrder: 0);
        await harness.GroupService.UpdatePlacementAsync(group.Id, secondary.MonitorId, new PixelRect(200, 100, 480, 540));
        // 主屏 150% 间距 115×117；副屏 100% 实际吸附网格为 77×78
        harness.AddIcon(@"C:\D\a.txt", secondary.MonitorId, 255, 158, 77, 78);
        harness.AddIcon(@"C:\D\b.txt", secondary.MonitorId, 332, 158, 77, 78);
        harness.AddIcon(@"C:\D\c.txt", secondary.MonitorId, 486, 158, 77, 78);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", group.Id);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\b.txt", "b.txt", group.Id);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\c.txt", "c.txt", group.Id);

        await harness.Coordinator.InitializeAsync();

        // 按 77×78 单元格与副屏晶格原点 (24,2) 排布：三个图标应排到 255 / 332 / 409
        Assert.Equal((255, 158), harness.IconHost.GetPosition(@"C:\D\a.txt"));
        Assert.Equal((332, 158), harness.IconHost.GetPosition(@"C:\D\b.txt"));
        Assert.Equal((409, 158), harness.IconHost.GetPosition(@"C:\D\c.txt"));
    }

    [Fact]
    public async Task MovedIcon_WhenMonitorResolutionChangedBeforeEvent_DoesNotRemoveMembership()
    {
        using var harness = new CoordinatorHarness();
        var primary = new MonitorDescriptor(
            MonitorId,
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1528),
            1.5,
            true);
        var secondary = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(2560, 0, 1920, 1080),
            new PixelRect(2560, 0, 1920, 1040),
            1.0,
            false);
        harness.MonitorService.SetMonitors(primary, secondary);
        var group = harness.AddGroup("g1", "常用软件", 1400, 480, 480, 540, collapsed: false, sortOrder: 0);
        await harness.GroupService.UpdatePlacementAsync(group.Id, secondary.MonitorId, new PixelRect(1400, 480, 480, 540));
        harness.AddIcon(@"C:\D\doc.txt", secondary.MonitorId, 1487, 548, 77, 78);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\doc.txt", "doc.txt", group.Id);
        await harness.Coordinator.InitializeAsync();

        // 副屏分辨率缩小：系统立即把越界图标搬到主屏，此时 MonitorsChanged 尚未触发；不应误删归属
        var smallerSecondary = new MonitorDescriptor(
            secondary.MonitorId,
            new PixelRect(2560, 0, 1280, 720),
            new PixelRect(2560, 0, 1280, 672),
            1.0,
            false);
        harness.MonitorService.SetMonitors(primary, smallerSecondary);
        harness.IconHost.SimulateUserMove(@"C:\D\doc.txt", MonitorId, 840, 236);
        await Task.Delay(80);
        Assert.NotNull(await harness.ItemService.GetByFilePathAsync(@"C:\D\doc.txt"));

        // MonitorsChanged 到达：分组钳制到新工作区 (800,132)，归属保留并排入钳制后的面板
        harness.MonitorService.RaiseMonitorsChanged();
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.X == 800 && saved.Y == 132;
        });
        var item = await harness.ItemService.GetByFilePathAsync(@"C:\D\doc.txt");
        Assert.NotNull(item);
        Assert.Equal(group.Id, item.GroupId);
        var pos = harness.IconHost.GetPosition(@"C:\D\doc.txt");
        Assert.InRange(pos.X, 800, 800 + 480);
        Assert.InRange(pos.Y, 132, 132 + 540);
    }

    [Fact]
    public async Task MonitorsChanged_Disconnect_PreservesMembershipAndMigratesIcons_ThenRestores()
    {
        using var harness = new CoordinatorHarness();
        var primary = new MonitorDescriptor(
            MonitorId,
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1528),
            1.5,
            true);
        var secondary = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(2560, 0, 1920, 1080),
            new PixelRect(2560, 0, 1920, 1040),
            1.0,
            false);
        harness.MonitorService.SetMonitors(primary, secondary);

        var group = harness.AddGroup("g1", "常用软件", 200, 100, 480, 540, collapsed: false, sortOrder: 0);
        await harness.GroupService.UpdatePlacementAsync(group.Id, secondary.MonitorId, new PixelRect(200, 100, 480, 540));
        harness.AddIcon(@"C:\D\primary.txt", MonitorId, 35, 2);
        harness.AddIcon(@"C:\D\doc.txt", secondary.MonitorId, 255, 236);
        await harness.ItemService.AssignToGroupAsync(@"C:\D\doc.txt", "doc.txt", group.Id);
        await harness.Coordinator.InitializeAsync();
        Assert.Equal((255, 236), harness.IconHost.GetPosition(@"C:\D\doc.txt"));

        // 副屏断开：系统可能先把副屏图标搬到主屏；此时图标移动事件不应把归属记录删掉
        harness.MonitorService.SetMonitors(primary);
        harness.IconHost.SimulateUserMove(@"C:\D\doc.txt", MonitorId, 300, 300);
        await Task.Delay(80);
        Assert.NotNull(await harness.ItemService.GetByFilePathAsync(@"C:\D\doc.txt"));

        // MonitorsChanged 到达：分组迁移主屏，归属保留并重新排入迁移后的内容区
        harness.MonitorService.RaiseMonitorsChanged();
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.MonitorId == MonitorId;
        });
        var migrated = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(migrated);
        Assert.InRange(migrated.X, 0, 2560 - migrated.Width);
        Assert.InRange(migrated.Y, 0, 1528 - migrated.Height);
        var item = await harness.ItemService.GetByFilePathAsync(@"C:\D\doc.txt");
        Assert.NotNull(item);
        Assert.Equal(group.Id, item.GroupId);
        var migratedPos = harness.IconHost.GetPosition(@"C:\D\doc.txt");
        Assert.InRange(migratedPos.X, migrated.X, migrated.X + migrated.Width);
        Assert.InRange(migratedPos.Y, migrated.Y, migrated.Y + migrated.Height);

        // 副屏恢复：分组回到副屏原位置，图标重新排入副屏内容区
        harness.MonitorService.SetMonitors(primary, secondary);
        harness.MonitorService.RaiseMonitorsChanged();
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.MonitorId == secondary.MonitorId;
        });
        var restored = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(restored);
        Assert.Equal((200, 100, 480, 540), (restored.X, restored.Y, restored.Width, restored.Height));
        var restoredPos = harness.IconHost.GetPosition(@"C:\D\doc.txt");
        Assert.InRange(restoredPos.X, restored.X, restored.X + restored.Width);
        Assert.InRange(restoredPos.Y, restored.Y, restored.Y + restored.Height);
        Assert.Equal(group.Id, (await harness.ItemService.GetByFilePathAsync(@"C:\D\doc.txt"))!.GroupId);
    }

    [Fact]
    public async Task MonitorsChanged_MigratesGroupToPrimary_AndRestoresWhenMonitorReturns()
    {
        using var harness = new CoordinatorHarness();
        var primary = new MonitorDescriptor(
            MonitorId,
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1528),
            1.5,
            true);
        var secondary = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(2560, 0, 1920, 1080),
            new PixelRect(2560, 0, 1920, 1040),
            1.0,
            false);
        harness.MonitorService.SetMonitors(primary, secondary);

        var group = harness.AddGroup("g1", "常用软件", 200, 100, 480, 540, collapsed: false, sortOrder: 0);
        await harness.GroupService.UpdatePlacementAsync(group.Id, secondary.MonitorId, new PixelRect(200, 100, 480, 540));
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.Coordinator.InitializeAsync();

        // 副屏断开：分组迁移回主显示器可视区域（不丢失数据）
        harness.MonitorService.SetMonitors(primary);
        harness.MonitorService.RaiseMonitorsChanged();
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.MonitorId == MonitorId;
        });
        var migrated = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(migrated);
        Assert.Equal(MonitorId, migrated.MonitorId);
        Assert.InRange(migrated.X, 0, 2560 - migrated.Width);
        Assert.InRange(migrated.Y, 0, 1528 - migrated.Height);

        // 副屏恢复：优先回到原显示器原位置
        harness.MonitorService.SetMonitors(primary, secondary);
        harness.MonitorService.RaiseMonitorsChanged();
        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.MonitorId == secondary.MonitorId;
        });
        var restored = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(restored);
        Assert.Equal(secondary.MonitorId, restored.MonitorId);
        Assert.Equal((200, 100, 480, 540), (restored.X, restored.Y, restored.Width, restored.Height));
    }

    [Fact]
    public async Task MonitorsChanged_ClampsGroupIntoShrunkWorkArea()
    {
        using var harness = new CoordinatorHarness();
        var group = harness.AddGroup("g1", "常用软件", 2300, 1200, 480, 540, collapsed: false, sortOrder: 0);
        harness.AddIcon(@"C:\D\a.txt", 35, 2);
        await harness.Coordinator.InitializeAsync();

        // 分辨率 / 工作区缩小：越界分组钳制到工作区内并保存
        var smaller = new MonitorDescriptor(
            MonitorId,
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            1.5,
            true);
        harness.MonitorService.SetMonitors(smaller);
        harness.MonitorService.RaiseMonitorsChanged();

        await WaitUntilAsync(async () =>
        {
            var saved = await harness.GroupRepository.GetByIdAsync(group.Id);
            return saved is not null && saved.X == 1920 - 480 && saved.Y == 1040 - 540;
        });
        var clamped = await harness.GroupRepository.GetByIdAsync(group.Id);
        Assert.NotNull(clamped);
        Assert.Equal((1440, 500), (clamped.X, clamped.Y));
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (int i = 0; i < 100; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("等待条件超时。");
    }

    private sealed class CoordinatorHarness : IDisposable
    {
        public MemoryGroupRepository GroupRepository { get; } = new();
        public MemoryItemRepository ItemRepository { get; } = new();
        public FakeAppSettingsService Settings { get; } = new();
        public FakeLogger Logger { get; } = new();
        public FakeIconHost IconHost { get; } = new();
        public FakePanelHost PanelHost { get; } = new();
        public FakeMonitorService MonitorService { get; } = new();
        public DesktopGroupService GroupService { get; }
        public DesktopItemService ItemService { get; }
        public DesktopLayoutCoordinator Coordinator { get; }

        public CoordinatorHarness()
        {
            GroupService = new DesktopGroupService(GroupRepository, Settings, Logger);
            ItemService = new DesktopItemService(ItemRepository);
            Coordinator = new DesktopLayoutCoordinator(
                GroupService,
                ItemService,
                IconHost,
                PanelHost,
                MonitorService,
                Settings,
                Logger);
        }

        public DesktopGroup AddGroup(
            string id,
            string name,
            int x,
            int y,
            int width,
            int height,
            bool collapsed,
            int sortOrder)
        {
            var group = new DesktopGroup
            {
                Id = id,
                Name = name,
                MonitorId = MonitorId,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                IsCollapsed = collapsed,
                SortOrder = sortOrder
            };
            GroupRepository.Groups.Add(group);
            return group;
        }

        public void AddIcon(string path, int x, int y) => AddIcon(path, MonitorId, x, y, 115, 117);

        public void AddIcon(string path, string monitorId, int x, int y) => AddIcon(path, monitorId, x, y, 115, 117);

        public void AddIcon(string path, string monitorId, int x, int y, int width, int height)
        {
            IconHost.Icons.Add(new DesktopIconInfo
            {
                FilePath = path,
                DisplayName = Path.GetFileName(path),
                MonitorId = monitorId,
                X = x,
                Y = y,
                Width = width,
                Height = height
            });
        }

        public void AddVirtualIcon(string itemKey, string displayName, bool isFolder, int x, int y)
        {
            IconHost.Icons.Add(new DesktopIconInfo
            {
                FilePath = null,
                ItemKey = itemKey,
                DisplayName = displayName,
                IsFolder = isFolder,
                MonitorId = MonitorId,
                X = x,
                Y = y,
                Width = 115,
                Height = 117
            });
        }

        public void Dispose() => Coordinator.Dispose();
    }

    private sealed class MemoryGroupRepository : IDesktopGroupRepository
    {
        public List<DesktopGroup> Groups { get; } = [];

        public Task<IReadOnlyList<DesktopGroup>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DesktopGroup>>(Groups.OrderBy(g => g.SortOrder).ToList());

        public Task<DesktopGroup?> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Groups.FirstOrDefault(g => g.Id == id));

        public Task UpsertAsync(DesktopGroup group, CancellationToken cancellationToken = default)
        {
            Groups.RemoveAll(g => g.Id == group.Id);
            Groups.Add(group);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
        {
            Groups.RemoveAll(g => g.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryItemRepository : IDesktopItemRepository
    {
        public List<DesktopItem> Items { get; } = [];

        public Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DesktopItem>>(Items.ToList());

        public Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DesktopItem>>(Items.Where(i => i.GroupId == groupId).OrderBy(i => i.SortOrder).ToList());

        public Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(i => string.Equals(i.FilePath, filePath, StringComparison.OrdinalIgnoreCase)));

        public Task UpsertAsync(DesktopItem item, CancellationToken cancellationToken = default)
        {
            var existing = Items.FirstOrDefault(i => string.Equals(i.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase));
            if (existing is not null && !ReferenceEquals(existing, item))
            {
                Items.Remove(existing);
            }

            Items.RemoveAll(i => i.Id == item.Id);
            Items.Add(item);
            return Task.CompletedTask;
        }

        public Task DeleteByFilePathAsync(string filePath, CancellationToken cancellationToken = default)
        {
            Items.RemoveAll(i => string.Equals(i.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
            return Task.CompletedTask;
        }

        public Task UpdateSortOrdersAsync(
            string groupId,
            IReadOnlyDictionary<string, int> sortOrderByItemId,
            CancellationToken cancellationToken = default)
        {
            foreach (var item in Items.Where(i => i.GroupId == groupId))
            {
                if (sortOrderByItemId.TryGetValue(item.Id, out var order))
                {
                    item.SortOrder = order;
                }
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeAppSettingsService : IAppSettingsService
    {
        public AppPreferences Preferences { get; set; } = new();

        public Task<AppPreferences> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Preferences);

        public Task SaveAsync(AppPreferences preferences, CancellationToken cancellationToken = default)
        {
            Preferences = preferences;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeLogger : IAppLogger
    {
        public List<string> Messages { get; } = [];

        public void Trace(string message) { }

        public void Debug(string message) { }

        public void Info(string message) => Messages.Add(message);

        public void Warn(string message) => Messages.Add(message);

        public void Error(string message, Exception? exception = null) => Messages.Add(message);
    }

    private sealed class FakeMonitorService : IMonitorService
    {
        private List<MonitorDescriptor> _monitors =
        [
            new MonitorDescriptor(
                MonitorId,
                new PixelRect(0, 0, 2560, 1600),
                new PixelRect(0, 0, 2560, 1528),
                1.5,
                true)
        ];

        public event EventHandler? MonitorsChanged;

        public void SetMonitors(params MonitorDescriptor[] monitors) => _monitors = monitors.ToList();

        public void RaiseMonitorsChanged() => MonitorsChanged?.Invoke(this, EventArgs.Empty);

        public IReadOnlyList<MonitorDescriptor> GetMonitors() => _monitors;

        public MonitorDescriptor GetPrimaryMonitor() =>
            _monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? _monitors[0];
    }

    private sealed class FakeIconHost : IDesktopIconHost
    {
        public List<DesktopIconInfo> Icons { get; } = [];

        public event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged;

        public event EventHandler? ShellRestarted
        {
            add { }
            remove { }
        }

        public Task<IReadOnlyList<DesktopIconInfo>> GetIconsAsync(CancellationToken cancellationToken = default)
        {
            var snapshot = Icons.Select(Clone).ToList();
            return Task.FromResult<IReadOnlyList<DesktopIconInfo>>(snapshot);
        }

        public Task<bool> SetIconPositionAsync(
            string itemKey,
            string monitorId,
            PixelPoint position,
            CancellationToken cancellationToken = default)
        {
            var icon = Icons.FirstOrDefault(i => string.Equals(i.Key, itemKey, StringComparison.OrdinalIgnoreCase));
            if (icon is null)
            {
                return Task.FromResult(false);
            }

            var index = Icons.IndexOf(icon);
            Icons[index] = new DesktopIconInfo
            {
                FilePath = icon.FilePath,
                ItemKey = icon.ItemKey,
                DisplayName = icon.DisplayName,
                IsFolder = icon.IsFolder,
                MonitorId = monitorId,
                X = position.X,
                Y = position.Y,
                Width = icon.Width,
                Height = icon.Height
            };
            return Task.FromResult(true);
        }

        public async Task<int> SetIconPositionsAsync(
            string monitorId,
            IReadOnlyList<DesktopIconMove> moves,
            CancellationToken cancellationToken = default)
        {
            var moved = 0;
            foreach (var move in moves)
            {
                if (await SetIconPositionAsync(move.ItemKey, monitorId, move.Position, cancellationToken))
                {
                    moved++;
                }
            }

            return moved;
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public (int X, int Y) GetPosition(string itemKey)
        {
            var icon = Icons.First(i => string.Equals(i.Key, itemKey, StringComparison.OrdinalIgnoreCase));
            return (icon.X, icon.Y);
        }

        public void SimulateUserMove(string itemKey, int x, int y) =>
            SimulateUserMove(itemKey, null, x, y);

        /// <summary>模拟用户拖动或系统在显示器变化时自动搬移图标（monitorId 为 null 时保持原显示器）。</summary>
        public void SimulateUserMove(string itemKey, string? monitorId, int x, int y)
        {
            var icon = Icons.First(i => string.Equals(i.Key, itemKey, StringComparison.OrdinalIgnoreCase));
            var index = Icons.IndexOf(icon);
            Icons[index] = new DesktopIconInfo
            {
                FilePath = icon.FilePath,
                ItemKey = icon.ItemKey,
                DisplayName = icon.DisplayName,
                IsFolder = icon.IsFolder,
                MonitorId = monitorId ?? icon.MonitorId,
                X = x,
                Y = y,
                Width = icon.Width,
                Height = icon.Height
            };
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Moved,
                FilePath = icon.Key
            });
        }

        public void SimulateRename(string oldPath, string newPath, string newDisplayName)
        {
            var icon = Icons.First(i => string.Equals(i.Key, oldPath, StringComparison.OrdinalIgnoreCase));
            var index = Icons.IndexOf(icon);
            Icons[index] = new DesktopIconInfo
            {
                FilePath = newPath,
                ItemKey = null,
                DisplayName = newDisplayName,
                IsFolder = icon.IsFolder,
                MonitorId = icon.MonitorId,
                X = icon.X,
                Y = icon.Y,
                Width = icon.Width,
                Height = icon.Height
            };
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Renamed,
                OldFilePath = oldPath,
                FilePath = newPath
            });
        }

        public void SimulateRemove(string itemKey)
        {
            Icons.RemoveAll(i => string.Equals(i.Key, itemKey, StringComparison.OrdinalIgnoreCase));
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Removed,
                FilePath = itemKey
            });
        }

        /// <summary>模拟虚拟图标 Key 变化且新 Key 未进入当前图标快照（用于验证 Renamed 兜底显示名）。</summary>
        public void SimulateVirtualKeyRename(string oldKey, string newKey)
        {
            Icons.RemoveAll(i => string.Equals(i.Key, oldKey, StringComparison.OrdinalIgnoreCase));
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Renamed,
                OldFilePath = oldKey,
                FilePath = newKey
            });
        }

        private static DesktopIconInfo Clone(DesktopIconInfo icon) =>
            new()
            {
                FilePath = icon.FilePath,
                ItemKey = icon.ItemKey,
                DisplayName = icon.DisplayName,
                IsFolder = icon.IsFolder,
                MonitorId = icon.MonitorId,
                X = icon.X,
                Y = icon.Y,
                Width = icon.Width,
                Height = icon.Height
            };
    }

    private sealed class FakePanelHost : IDesktopGroupPanelHost
    {
        public Dictionary<string, DesktopGroupPanel> Panels { get; } = new(StringComparer.Ordinal);

        public event EventHandler<DesktopGroupActionRequestedEventArgs>? ActionRequested
        {
            add { }
            remove { }
        }

        public event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanged;

        public event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanging;

        public void RaiseBoundsChanged(string groupId, string monitorId, PixelRect bounds) =>
            BoundsChanged?.Invoke(this, new DesktopGroupBoundsChangedEventArgs(groupId, monitorId, bounds));

        public void RaiseBoundsChanging(string groupId, string monitorId, PixelRect bounds) =>
            BoundsChanging?.Invoke(this, new DesktopGroupBoundsChangedEventArgs(groupId, monitorId, bounds));

        public Task ShowPanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default)
        {
            Panels[panel.GroupId] = panel;
            return Task.CompletedTask;
        }

        public Task UpdatePanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default)
        {
            Panels[panel.GroupId] = panel;
            return Task.CompletedTask;
        }

        public Task HidePanelAsync(string groupId, CancellationToken cancellationToken = default)
        {
            Panels.Remove(groupId);
            return Task.CompletedTask;
        }

        public Task HideAllPanelsAsync(CancellationToken cancellationToken = default)
        {
            Panels.Clear();
            return Task.CompletedTask;
        }
    }
}
