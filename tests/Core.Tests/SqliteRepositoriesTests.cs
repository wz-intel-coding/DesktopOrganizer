using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Infrastructure.Database;
using Microsoft.Data.Sqlite;

namespace Core.Tests;

public sealed class SqliteRepositoriesTests : IAsyncLifetime
{
    private readonly TempTestDirectory _temp = new();
    private SqliteDesktopGroupRepository _groups = null!;
    private SqliteDesktopItemRepository _items = null!;
    private SqliteWidgetRepository _widgets = null!;
    private SqliteAppSettingsRepository _settings = null!;

    public async Task InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await new SqliteDatabaseInitializer(factory).InitializeAsync();
        _groups = new SqliteDesktopGroupRepository(factory);
        _items = new SqliteDesktopItemRepository(factory);
        _widgets = new SqliteWidgetRepository(factory);
        _settings = new SqliteAppSettingsRepository(factory);
    }

    public Task DisposeAsync()
    {
        _temp.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task DesktopGroup_UpsertGetUpdateDelete_Roundtrip()
    {
        var group = new DesktopGroup
        {
            Id = "group-1",
            Name = "工作文件",
            X = 100,
            Y = 120,
            Width = 320,
            Height = 360,
            MonitorId = @"\\.\DISPLAY1",
            BackgroundColor = "#1F2A37",
            Opacity = 0.55,
            IsCollapsed = true,
            IsLocked = true,
            SortOrder = 2
        };

        await _groups.UpsertAsync(group);

        var loaded = await _groups.GetByIdAsync("group-1");
        Assert.NotNull(loaded);
        Assert.Equal("工作文件", loaded.Name);
        Assert.Equal(100, loaded.X);
        Assert.Equal(120, loaded.Y);
        Assert.Equal(320, loaded.Width);
        Assert.Equal(360, loaded.Height);
        Assert.Equal(@"\\.\DISPLAY1", loaded.MonitorId);
        Assert.Equal("#1F2A37", loaded.BackgroundColor);
        Assert.Equal(0.55, loaded.Opacity, 3);
        Assert.True(loaded.IsCollapsed);
        Assert.True(loaded.IsLocked);
        Assert.Equal(2, loaded.SortOrder);

        group.Name = "常用软件";
        group.X = 500;
        group.Opacity = 0.8;
        group.IsCollapsed = false;
        await _groups.UpsertAsync(group);
        await _groups.UpsertAsync(new DesktopGroup
        {
            Id = "group-2",
            Name = "临时文件",
            Width = 320,
            Height = 360,
            MonitorId = @"\\.\DISPLAY1",
            SortOrder = 0
        });

        var all = await _groups.GetAllAsync();
        Assert.Equal(2, all.Count);
        Assert.Equal("group-2", all[0].Id);
        Assert.Equal("group-1", all[1].Id);

        var updated = await _groups.GetByIdAsync("group-1");
        Assert.NotNull(updated);
        Assert.Equal("常用软件", updated.Name);
        Assert.Equal(500, updated.X);
        Assert.Equal(0.8, updated.Opacity, 3);
        Assert.False(updated.IsCollapsed);

        await _groups.DeleteAsync("group-1");
        Assert.Null(await _groups.GetByIdAsync("group-1"));
        Assert.Single(await _groups.GetAllAsync());
    }

    [Fact]
    public async Task DesktopItem_UpsertGetAndReorder_Roundtrip()
    {
        await _groups.UpsertAsync(CreateGroup("group-1"));

        var first = new DesktopItem
        {
            Id = "item-1",
            FilePath = @"C:\Users\Test\Desktop\Report.docx",
            DisplayName = "Report.docx",
            GroupId = "group-1",
            SortOrder = 0
        };
        var second = new DesktopItem
        {
            Id = "item-2",
            FilePath = @"C:\Users\Test\Desktop\Photo.png",
            DisplayName = "Photo.png",
            GroupId = "group-1",
            SortOrder = 1
        };
        await _items.UpsertAsync(first);
        await _items.UpsertAsync(second);

        // FilePath 列使用 NOCASE 排序规则：大小写不同的同一路径应能查到
        var byPath = await _items.GetByFilePathAsync(@"c:\users\test\desktop\report.docx");
        Assert.NotNull(byPath);
        Assert.Equal("item-1", byPath.Id);

        var byGroup = await _items.GetByGroupAsync("group-1");
        Assert.Equal(2, byGroup.Count);
        Assert.Equal("item-1", byGroup[0].Id);

        first.DisplayName = "Report-2026.docx";
        await _items.UpsertAsync(first);
        var updated = await _items.GetByFilePathAsync(first.FilePath);
        Assert.NotNull(updated);
        Assert.Equal("Report-2026.docx", updated.DisplayName);

        await _items.UpdateSortOrdersAsync(
            "group-1",
            new Dictionary<string, int> { ["item-1"] = 1, ["item-2"] = 0 });
        var reordered = await _items.GetByGroupAsync("group-1");
        Assert.Equal("item-2", reordered[0].Id);
        Assert.Equal("item-1", reordered[1].Id);

        await _items.DeleteByFilePathAsync(first.FilePath);
        Assert.Null(await _items.GetByFilePathAsync(first.FilePath));
        Assert.Single(await _items.GetAllAsync());
    }

    [Fact]
    public async Task DesktopItems_DuplicateFilePath_Throws()
    {
        await _groups.UpsertAsync(CreateGroup("group-1"));
        await _items.UpsertAsync(new DesktopItem
        {
            Id = "item-1",
            FilePath = @"C:\Users\Test\Desktop\Report.docx",
            DisplayName = "Report.docx",
            GroupId = "group-1"
        });

        await Assert.ThrowsAsync<SqliteException>(() => _items.UpsertAsync(new DesktopItem
        {
            Id = "item-2",
            FilePath = @"c:\users\test\desktop\report.docx",
            DisplayName = "Report.docx",
            GroupId = "group-1"
        }));
    }

    [Fact]
    public async Task DeletingGroup_CascadesDesktopItems()
    {
        await _groups.UpsertAsync(CreateGroup("group-1"));
        await _items.UpsertAsync(new DesktopItem
        {
            Id = "item-1",
            FilePath = @"C:\Users\Test\Desktop\Report.docx",
            DisplayName = "Report.docx",
            GroupId = "group-1"
        });
        await _items.UpsertAsync(new DesktopItem
        {
            Id = "item-2",
            FilePath = @"C:\Users\Test\Desktop\Photo.png",
            DisplayName = "Photo.png",
            GroupId = "group-1"
        });

        await _groups.DeleteAsync("group-1");

        Assert.Empty(await _items.GetAllAsync());
    }

    [Fact]
    public async Task Widget_UpsertGetUpdateDelete_Roundtrip()
    {
        var widget = new WidgetInstance
        {
            Id = "widget-1",
            WidgetType = WidgetType.AnalogClock,
            MonitorId = @"\\.\DISPLAY1",
            X = 40,
            Y = 60,
            Width = 220,
            Height = 220,
            IsVisible = true,
            IsLocked = false,
            SettingsJson = "{\"showDate\":false}"
        };

        await _widgets.UpsertAsync(widget);

        var loaded = await _widgets.GetByIdAsync("widget-1");
        Assert.NotNull(loaded);
        Assert.Equal(WidgetType.AnalogClock, loaded.WidgetType);
        Assert.Equal(40, loaded.X);
        Assert.Equal(220, loaded.Width);
        Assert.True(loaded.IsVisible);
        Assert.False(loaded.IsLocked);
        Assert.Equal("{\"showDate\":false}", loaded.SettingsJson);

        widget.IsVisible = false;
        widget.IsLocked = true;
        widget.WidgetType = WidgetType.Calendar;
        await _widgets.UpsertAsync(widget);

        var updated = await _widgets.GetByIdAsync("widget-1");
        Assert.NotNull(updated);
        Assert.Equal(WidgetType.Calendar, updated.WidgetType);
        Assert.False(updated.IsVisible);
        Assert.True(updated.IsLocked);

        var all = await _widgets.GetAllAsync();
        Assert.Single(all);

        await _widgets.DeleteAsync("widget-1");
        Assert.Null(await _widgets.GetByIdAsync("widget-1"));
        Assert.Empty(await _widgets.GetAllAsync());
    }

    [Fact]
    public async Task AppSettings_SetGetGetAll_Works()
    {
        Assert.Null(await _settings.GetAsync("theme"));

        await _settings.SetAsync("theme", "Dark");
        await _settings.SetAsync("theme", "Light");
        await _settings.SetAsync("language", "zh-CN");

        Assert.Equal("Light", await _settings.GetAsync("theme"));

        var all = await _settings.GetAllAsync();
        Assert.Equal(2, all.Count);
        Assert.Equal("Light", all["theme"]);
        Assert.Equal("zh-CN", all["language"]);
    }

    [Fact]
    public async Task AppSettings_SetMany_UpsertsAllValues()
    {
        await _settings.SetAsync("theme", "Dark");

        await _settings.SetManyAsync(new Dictionary<string, string>
        {
            ["theme"] = "Light",
            ["language"] = "zh-CN",
            ["layoutLocked"] = "true"
        });

        var all = await _settings.GetAllAsync();
        Assert.Equal(3, all.Count);
        Assert.Equal("Light", all["theme"]);
        Assert.Equal("zh-CN", all["language"]);
        Assert.Equal("true", all["layoutLocked"]);
    }

    private static DesktopGroup CreateGroup(string id) =>
        new()
        {
            Id = id,
            Name = "测试分组",
            Width = 320,
            Height = 360,
            MonitorId = @"\\.\DISPLAY1"
        };
}
