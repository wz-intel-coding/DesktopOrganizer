using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Infrastructure.Database;

namespace Core.Tests;

public sealed class DesktopItemServiceTests : IAsyncLifetime
{
    private readonly TempTestDirectory _temp = new();
    private SqliteDesktopGroupRepository _groups = null!;
    private SqliteDesktopItemRepository _items = null!;
    private DesktopItemService _service = null!;

    public async Task InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await new SqliteDatabaseInitializer(factory).InitializeAsync();
        _groups = new SqliteDesktopGroupRepository(factory);
        _items = new SqliteDesktopItemRepository(factory);
        _service = new DesktopItemService(_items);
        await _groups.UpsertAsync(new DesktopOrganizer.Core.Models.DesktopGroup { Id = "g1", Name = "g1", Width = 320, Height = 360, MonitorId = @"\\.\DISPLAY1" });
        await _groups.UpsertAsync(new DesktopOrganizer.Core.Models.DesktopGroup { Id = "g2", Name = "g2", Width = 320, Height = 360, MonitorId = @"\\.\DISPLAY1" });
    }

    public Task DisposeAsync()
    {
        _temp.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task AssignToGroup_AppendsWithIncreasingSortOrder_AndMovesBetweenGroups()
    {
        await _service.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", "g1");
        await _service.AssignToGroupAsync(@"C:\D\b.txt", "b.txt", "g1");

        var g1 = await _service.GetByGroupAsync("g1");
        Assert.Equal(2, g1.Count);
        Assert.Equal(0, g1.First(i => i.FilePath == @"C:\D\a.txt").SortOrder);
        Assert.Equal(1, g1.First(i => i.FilePath == @"C:\D\b.txt").SortOrder);

        await _service.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", "g2");
        Assert.Single(await _service.GetByGroupAsync("g1"));
        var g2 = await _service.GetByGroupAsync("g2");
        Assert.Single(g2);
        Assert.Equal("g2", g2[0].GroupId);

        await _service.AssignToGroupAsync(@"C:\D\a.txt", "a-renamed.txt", "g2");
        Assert.Equal("a-renamed.txt", (await _service.GetByFilePathAsync(@"C:\D\a.txt"))!.DisplayName);
    }

    [Fact]
    public async Task ReorderGroup_AppliesRequestedOrderAndAppendsMissing()
    {
        await _service.AssignToGroupAsync(@"C:\D\a.txt", "a.txt", "g1");
        await _service.AssignToGroupAsync(@"C:\D\b.txt", "b.txt", "g1");
        await _service.AssignToGroupAsync(@"C:\D\c.txt", "c.txt", "g1");

        await _service.ReorderGroupAsync("g1", new[] { @"C:\D\c.txt", @"C:\D\a.txt" });

        var items = await _service.GetByGroupAsync("g1");
        Assert.Equal(0, items.First(i => i.FilePath == @"C:\D\c.txt").SortOrder);
        Assert.Equal(1, items.First(i => i.FilePath == @"C:\D\a.txt").SortOrder);
        Assert.Equal(2, items.First(i => i.FilePath == @"C:\D\b.txt").SortOrder);
    }

    [Fact]
    public async Task SyncRenamed_UpdatesTrackedPathOnly_AndRemoveDeletes()
    {
        await _service.AssignToGroupAsync(@"C:\D\old.txt", "old.txt", "g1");

        await _service.SyncRenamedAsync(@"C:\D\old.txt", @"C:\D\new.txt", "new.txt");
        Assert.Null(await _service.GetByFilePathAsync(@"C:\D\old.txt"));
        var renamed = await _service.GetByFilePathAsync(@"C:\D\new.txt");
        Assert.NotNull(renamed);
        Assert.Equal("new.txt", renamed.DisplayName);
        Assert.Equal("g1", renamed.GroupId);

        await _service.SyncRenamedAsync(@"C:\D\not-tracked.txt", @"C:\D\other.txt", "other.txt");
        var remaining = await _service.GetAllAsync();
        Assert.Single(remaining);
        Assert.Equal(@"C:\D\new.txt", remaining[0].FilePath);

        await _service.RemoveFromGroupAsync(@"C:\D\new.txt");
        Assert.Empty(await _service.GetAllAsync());
    }
}
