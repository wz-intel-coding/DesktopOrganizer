using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Infrastructure.Database;

namespace Core.Tests;

public sealed class DefaultGroupInitializerTests : IAsyncLifetime
{
    private readonly TempTestDirectory _temp = new();
    private readonly FakeLogger _logger = new();
    private SqliteDesktopGroupRepository _groups = null!;
    private AppSettingsService _settings = null!;
    private DesktopGroupService _groupService = null!;
    private FakeMonitorService _monitors = null!;

    public async Task InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await new SqliteDatabaseInitializer(factory).InitializeAsync();
        _groups = new SqliteDesktopGroupRepository(factory);
        _settings = new AppSettingsService(new SqliteAppSettingsRepository(factory), _logger);
        _groupService = new DesktopGroupService(_groups, _settings, _logger);
        _monitors = new FakeMonitorService(new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1552),
            1.5,
            IsPrimary: true));
    }

    public Task DisposeAsync()
    {
        _temp.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task EnsureInitialized_FirstRun_CreatesFourDefaultGroupsInOrderOnRightSide()
    {
        var initializer = new DefaultGroupInitializer(_groupService, _monitors, _settings, _logger);

        var created = await initializer.EnsureInitializedAsync();

        Assert.True(created);
        var groups = await _groupService.GetGroupsAsync();
        Assert.Equal(["常用软件", "工作文件", "文件夹", "临时文件"], groups.Select(group => group.Name));
        Assert.Equal([0, 1, 2, 3], groups.Select(group => group.SortOrder));
        Assert.All(groups, group => Assert.Equal(@"\\.\DISPLAY1", group.MonitorId));

        // 2560×1552 工作区 @150%：480×540、边距 36、间距 24；底部放不下 2 个时向左换列
        Assert.Equal(
            [
                new PixelRect(2044, 36, 480, 540),
                new PixelRect(2044, 600, 480, 540),
                new PixelRect(1540, 36, 480, 540),
                new PixelRect(1540, 600, 480, 540)
            ],
            groups.Select(group => new PixelRect(group.X, group.Y, group.Width, group.Height)));
        Assert.True((await _settings.LoadAsync()).DefaultGroupsInitialized);
    }

    [Fact]
    public async Task EnsureInitialized_AlreadyInitialized_DoesNotCreateAgain()
    {
        var initializer = new DefaultGroupInitializer(_groupService, _monitors, _settings, _logger);
        Assert.True(await initializer.EnsureInitializedAsync());

        // 用户删除全部分组后再次启动：不应重新创建默认分组
        foreach (var group in await _groupService.GetGroupsAsync())
        {
            await _groupService.DeleteGroupAsync(group.Id);
        }

        var createdAgain = await initializer.EnsureInitializedAsync();
        Assert.False(createdAgain);
        Assert.Empty(await _groupService.GetGroupsAsync());
    }

    [Fact]
    public async Task EnsureInitialized_ExistingGroupsWithoutFlag_SkipsCreationButSetsFlag()
    {
        await _groupService.CreateGroupAsync("我的分组", @"\\.\DISPLAY1", new PixelRect(10, 10, 320, 360));
        var initializer = new DefaultGroupInitializer(_groupService, _monitors, _settings, _logger);

        var created = await initializer.EnsureInitializedAsync();

        Assert.False(created);
        var groups = await _groupService.GetGroupsAsync();
        Assert.Single(groups);
        Assert.Equal("我的分组", groups[0].Name);
        Assert.True((await _settings.LoadAsync()).DefaultGroupsInitialized);
    }

    [Fact]
    public void FindNonOverlappingBounds_PrefersDefaultCandidate_AndAvoidsOccupiedRects()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1552),
            1.5,
            true);

        // 无冲突时与默认布局 ComputeDefaultBounds 的第 candidateIndex 个位置一致
        var defaults = DefaultGroupInitializer.ComputeDefaultBounds(monitor, 5);
        Assert.Equal(defaults[4], DefaultGroupInitializer.FindNonOverlappingBounds(monitor, 4, Array.Empty<PixelRect>()));

        // 默认候选位 (1036,36) 被用户移动过的分组占用 → 顺延到下一个不重叠空位 (1036,600)
        var occupied = new List<PixelRect> { new(1036, 36, 480, 540) };
        Assert.Equal(
            new PixelRect(1036, 600, 480, 540),
            DefaultGroupInitializer.FindNonOverlappingBounds(monitor, 4, occupied));

        // 继续占用下一个位置 → 继续寻找其他不重叠空位
        occupied.Add(new PixelRect(1036, 600, 480, 540));
        var found = DefaultGroupInitializer.FindNonOverlappingBounds(monitor, 4, occupied);
        Assert.DoesNotContain(occupied, rect => Overlaps(rect, found));
    }

    [Fact]
    public void FindNonOverlappingBounds_FallsBackToDefaultCandidate_WhenNoSpaceLeft()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1552),
            1.5,
            true);
        var defaults = DefaultGroupInitializer.ComputeDefaultBounds(monitor, 4);
        var wholeWorkArea = new List<PixelRect> { new(0, 0, 2560, 1552) };

        Assert.Equal(defaults[3], DefaultGroupInitializer.FindNonOverlappingBounds(monitor, 3, wholeWorkArea));
    }

    private static bool Overlaps(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width && a.X + a.Width > b.X && a.Y < b.Y + b.Height && a.Y + a.Height > b.Y;

    [Fact]
    public void ComputeDefaultBounds_UsesWorkAreaOffsetRelativeToMonitor()
    {
        // 副屏位于主屏右侧（全局坐标非零），工作区从任务栏上方开始：返回坐标应相对显示器左上角
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(1920, 0, 1920, 1080),
            new PixelRect(1920, 0, 1920, 1040),
            1.0,
            IsPrimary: false);

        var bounds = DefaultGroupInitializer.ComputeDefaultBounds(monitor, 2);

        Assert.Equal(
            [
                new PixelRect(1576, 24, 320, 360),
                new PixelRect(1576, 400, 320, 360)
            ],
            bounds);
    }

    private sealed class FakeMonitorService : IMonitorService
    {
        private readonly IReadOnlyList<MonitorDescriptor> _monitors;

        public FakeMonitorService(params MonitorDescriptor[] monitors)
        {
            _monitors = monitors;
        }

        public event EventHandler? MonitorsChanged
        {
            add { }
            remove { }
        }

        public IReadOnlyList<MonitorDescriptor> GetMonitors() => _monitors;

        public MonitorDescriptor GetPrimaryMonitor() => _monitors.First(monitor => monitor.IsPrimary);
    }
}
