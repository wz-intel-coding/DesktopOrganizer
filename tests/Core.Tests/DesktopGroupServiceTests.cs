using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Infrastructure.Database;

namespace Core.Tests;

public sealed class DesktopGroupServiceTests : IAsyncLifetime
{
    private readonly TempTestDirectory _temp = new();
    private readonly FakeLogger _logger = new();
    private SqliteDesktopGroupRepository _groups = null!;
    private AppSettingsService _settings = null!;
    private DesktopGroupService _service = null!;

    public async Task InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await new SqliteDatabaseInitializer(factory).InitializeAsync();
        _groups = new SqliteDesktopGroupRepository(factory);
        _settings = new AppSettingsService(new SqliteAppSettingsRepository(factory), _logger);
        _service = new DesktopGroupService(_groups, _settings, _logger);
    }

    public Task DisposeAsync()
    {
        _temp.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task CreateGroup_TrimsNameAndClampsMinimumSize()
    {
        var created = await _service.CreateGroupAsync(
            "  常用软件  ",
            @"\\.\DISPLAY1",
            new PixelRect(100, 120, 10, 10));

        Assert.Equal("常用软件", created.Name);
        Assert.Equal(GroupGridMetrics.MinGroupWidth, created.Width);
        Assert.Equal(GroupGridMetrics.MinGroupHeight, created.Height);
        Assert.Equal(0, created.SortOrder);
        Assert.Equal(0.60, created.Opacity, 3);

        var second = await _service.CreateGroupAsync("工作文件", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));
        Assert.Equal(1, second.SortOrder);
        Assert.Equal(2, (await _service.GetGroupsAsync()).Count);
    }

    [Fact]
    public async Task GroupUpdates_PersistThroughRepository()
    {
        var created = await _service.CreateGroupAsync("分组", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));

        await _service.RenameGroupAsync(created.Id, "  新名称 ");
        await _service.UpdateBoundsAsync(created.Id, 50, 60, 400, 500);
        await _service.SetAppearanceAsync(created.Id, "#243447", 0.8);
        await _service.SetCollapsedAsync(created.Id, true);
        await _service.SetLockedAsync(created.Id, true);

        var loaded = await _groups.GetByIdAsync(created.Id);
        Assert.NotNull(loaded);
        Assert.Equal("新名称", loaded.Name);
        Assert.Equal(50, loaded.X);
        Assert.Equal(60, loaded.Y);
        Assert.Equal(400, loaded.Width);
        Assert.Equal(500, loaded.Height);
        Assert.Equal("#243447", loaded.BackgroundColor);
        Assert.Equal(0.8, loaded.Opacity, 3);
        Assert.True(loaded.IsCollapsed);
        Assert.True(loaded.IsLocked);
    }

    [Fact]
    public async Task UpdatePlacement_UpdatesMonitorAndClampsMinimumSize()
    {
        var created = await _service.CreateGroupAsync("分组", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));

        await _service.UpdatePlacementAsync(created.Id, @"\\.\DISPLAY2", new PixelRect(40, 50, 10, 20));

        var loaded = await _groups.GetByIdAsync(created.Id);
        Assert.NotNull(loaded);
        Assert.Equal(@"\\.\DISPLAY2", loaded.MonitorId);
        Assert.Equal(40, loaded.X);
        Assert.Equal(50, loaded.Y);
        Assert.Equal(GroupGridMetrics.MinGroupWidth, loaded.Width);
        Assert.Equal(GroupGridMetrics.MinGroupHeight, loaded.Height);

        await _service.UpdatePlacementAsync(created.Id, @"\\.\DISPLAY2", new PixelRect(60, 70, 500, 600));
        loaded = await _groups.GetByIdAsync(created.Id);
        Assert.NotNull(loaded);
        Assert.Equal((60, 70, 500, 600), (loaded.X, loaded.Y, loaded.Width, loaded.Height));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.UpdatePlacementAsync(created.Id, "   ", new PixelRect(0, 0, 320, 360)));
    }

    [Fact]
    public async Task InvalidInputs_Throw()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateGroupAsync("   ", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateGroupAsync(new string('a', 31), @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360)));

        var group = await _service.CreateGroupAsync("分组", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.SetAppearanceAsync(group.Id, "red", 0.5));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _service.SetAppearanceAsync(group.Id, "#112233", 1.5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RenameGroupAsync("missing", "x"));
    }

    [Fact]
    public async Task CreateAndRenameGroup_RejectDuplicateNamesIgnoringCaseAndWhitespace()
    {
        var existing = await _service.CreateGroupAsync("WorkFiles", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));

        // D-8：创建重名（忽略大小写与首尾空白）应被拒绝
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateGroupAsync("  workfiles ", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360)));

        // D-8：重命名为其他分组的名称应被拒绝
        var other = await _service.CreateGroupAsync("临时文件", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RenameGroupAsync(other.Id, "WORKFILES"));

        // 重命名为自身名称（包括大小写变化）不应被拒绝
        await _service.RenameGroupAsync(existing.Id, "workfiles");
        await _service.RenameGroupAsync(existing.Id, "工作文件");
        var loaded = await _groups.GetByIdAsync(existing.Id);
        Assert.NotNull(loaded);
        Assert.Equal("工作文件", loaded.Name);
    }

    [Fact]
    public async Task CreateGroup_ChineseNamesDoNotNeedDatabaseConstraint_ServiceHandlesUniqueness()
    {
        await _service.CreateGroupAsync("文件夹", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateGroupAsync("文件夹", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360)));
        Assert.Single(await _service.GetGroupsAsync());
    }

    [Fact]
    public async Task DeleteGroup_RemovesFromRepository_AndSetAllVisiblePersistsPreference()
    {
        var group = await _service.CreateGroupAsync("分组", @"\\.\DISPLAY1", new PixelRect(0, 0, 320, 360));
        await _service.DeleteGroupAsync(group.Id);
        Assert.Null(await _groups.GetByIdAsync(group.Id));

        await _service.SetAllVisibleAsync(false);
        var preferences = await _settings.LoadAsync();
        Assert.False(preferences.GroupsVisible);

        await _service.SetAllVisibleAsync(true);
        Assert.True((await _settings.LoadAsync()).GroupsVisible);
    }
}
