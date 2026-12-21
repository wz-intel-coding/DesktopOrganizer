using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Infrastructure.Database;

namespace Core.Tests;

public sealed class AutoOrganizeServiceTests : IAsyncLifetime
{
    private const string MonitorId = @"\\.\DISPLAY1";

    private readonly TempTestDirectory _temp = new();
    private readonly FakeLogger _logger = new();
    private readonly FakeIconHost _icons = new();
    private readonly FakeMonitorService _monitors = new();
    private SqliteDesktopGroupRepository _groups = null!;
    private SqliteDesktopItemRepository _items = null!;
    private DesktopGroupService _groupService = null!;
    private DesktopItemService _itemService = null!;

    public async Task InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await new SqliteDatabaseInitializer(factory).InitializeAsync();
        _groups = new SqliteDesktopGroupRepository(factory);
        _items = new SqliteDesktopItemRepository(factory);
        var settings = new AppSettingsService(new SqliteAppSettingsRepository(factory), _logger);
        _groupService = new DesktopGroupService(_groups, settings, _logger);
        _itemService = new DesktopItemService(_items);
    }

    public Task DisposeAsync()
    {
        _temp.Dispose();
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(@"C:\D\setup.EXE", false, DesktopItemCategory.Application)]
    [InlineData(@"C:\D\app.lnk", false, DesktopItemCategory.Application)]
    [InlineData(@"C:\D\site.url", false, DesktopItemCategory.Application)]
    [InlineData(@"C:\D\photo.JPEG", false, DesktopItemCategory.Image)]
    [InlineData(@"C:\D\banner.PNG", false, DesktopItemCategory.Image)]
    [InlineData(@"C:\D\report.PDF", false, DesktopItemCategory.Document)]
    [InlineData(@"C:\D\sheet.XLSX", false, DesktopItemCategory.Document)]
    [InlineData(@"C:\D\notes.txt", false, DesktopItemCategory.Document)]
    [InlineData(@"C:\D\clip.MP4", false, DesktopItemCategory.Video)]
    [InlineData(@"C:\D\movie.mov", false, DesktopItemCategory.Video)]
    [InlineData(@"C:\D\data.xyz", false, DesktopItemCategory.Other)]
    [InlineData(@"C:\D\noext", false, DesktopItemCategory.Other)]
    [InlineData(@"C:\D\folder.pdf", true, DesktopItemCategory.Folder)]
    public void Classify_FollowsRuleTable_CaseInsensitive_FolderFirst(
        string filePath,
        bool isFolder,
        DesktopItemCategory expected)
    {
        Assert.Equal(expected, DesktopItemClassifier.Classify(filePath, isFolder));
    }

    [Fact]
    public async Task Preview_GroupsUngroupedItemsByCategory_IncludesVirtualIcons_ExcludesAssigned()
    {
        var existing = await _groupService.CreateGroupAsync("文档", MonitorId, new PixelRect(0, 0, 320, 360));
        _icons.Icons.AddRange(new[]
        {
            Icon(@"C:\D\a.pdf", "a.pdf", false),
            Icon(@"C:\D\already.txt", "already.txt", false),
            Icon(@"C:\D\folder.txt", "folder.txt", true),
            Icon(@"C:\D\setup.exe", "setup.exe", false),
            Icon(@"C:\D\photo.jpeg", "photo.jpeg", false),
            Icon(@"C:\D\movie.mp4", "movie.mp4", false),
            Icon(@"C:\D\data.bin", "data.bin", false),
            VirtualIcon("shell:recycle", "回收站", isFolder: true),
            VirtualIcon("shell:control", "控制面板", isFolder: false)
        });
        await _itemService.AssignToGroupAsync(@"C:\D\already.txt", "already.txt", existing.Id);
        var service = CreateService();

        var preview = await service.PreviewAsync();

        Assert.Equal(
            ["应用程序", "图片", "文档", "视频", "文件夹", "其他"],
            preview.Categories.Select(category => category.TargetGroupName));

        var document = preview.Categories.Single(category => category.Category == DesktopItemCategory.Document);
        Assert.True(document.TargetGroupExists);
        Assert.Equal([@"C:\D\a.pdf"], document.Items.Select(item => item.FilePath));

        // 系统虚拟图标（回收站等）同样参与分类：回收站为文件夹类，控制面板为其他类
        var folder = preview.Categories.Single(category => category.Category == DesktopItemCategory.Folder);
        Assert.False(folder.TargetGroupExists);
        Assert.Equal([@"C:\D\folder.txt", "shell:recycle"], folder.Items.Select(item => item.Key));

        var other = preview.Categories.Single(category => category.Category == DesktopItemCategory.Other);
        Assert.Equal([@"C:\D\data.bin", "shell:control"], other.Items.Select(item => item.Key));
    }

    [Fact]
    public async Task Apply_CreatesOrReusesGroups_AssignsMembership_AndIsIdempotent()
    {
        // D-1 / D-8：已有同名「文件夹」分组应被复用而非新建
        var folderGroup = await _groupService.CreateGroupAsync("文件夹", MonitorId, new PixelRect(0, 0, 320, 360));
        _icons.Icons.AddRange(new[]
        {
            Icon(@"C:\D\a.pdf", "a.pdf", false),
            Icon(@"C:\D\setup.exe", "setup.exe", false),
            Icon(@"C:\D\folder1", "folder1", true),
            VirtualIcon("shell:recycle", "回收站", isFolder: true)
        });
        var service = CreateService();
        var preview = await service.PreviewAsync();
        Assert.Equal(3, preview.Categories.Count);

        await service.ApplyAsync(preview);

        var groups = await _groupService.GetGroupsAsync();
        Assert.Equal(3, groups.Count);
        var applicationGroup = groups.Single(group => group.Name == "应用程序");
        var documentGroup = groups.Single(group => group.Name == "文档");
        Assert.Equal(
            documentGroup.Id,
            (await _itemService.GetByFilePathAsync(@"C:\D\a.pdf"))!.GroupId);
        Assert.Equal(
            applicationGroup.Id,
            (await _itemService.GetByFilePathAsync(@"C:\D\setup.exe"))!.GroupId);
        Assert.Equal(
            folderGroup.Id,
            (await _itemService.GetByFilePathAsync(@"C:\D\folder1"))!.GroupId);
        // 虚拟图标以 Key（shell:recycle）写入归属记录
        Assert.Equal(
            folderGroup.Id,
            (await _itemService.GetByFilePathAsync("shell:recycle"))!.GroupId);

        // 幂等：再次预览不应包含已归类的项目
        var secondPreview = await service.PreviewAsync();
        Assert.Empty(secondPreview.Categories);
    }

    private AutoOrganizeService CreateService() =>
        new(_icons, _itemService, _groupService, _monitors, _logger);

    private static DesktopIconInfo Icon(string path, string displayName, bool isFolder) =>
        new()
        {
            FilePath = path,
            DisplayName = displayName,
            IsFolder = isFolder,
            MonitorId = MonitorId,
            X = 0,
            Y = 0,
            Width = 115,
            Height = 117
        };

    private static DesktopIconInfo VirtualIcon(string itemKey, string displayName, bool isFolder) =>
        new()
        {
            FilePath = null,
            ItemKey = itemKey,
            DisplayName = displayName,
            IsFolder = isFolder,
            MonitorId = MonitorId,
            X = 0,
            Y = 0,
            Width = 115,
            Height = 117
        };

    private sealed class FakeIconHost : IDesktopIconHost
    {
        public List<DesktopIconInfo> Icons { get; } = [];

        public event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged
        {
            add { }
            remove { }
        }

        public event EventHandler? ShellRestarted
        {
            add { }
            remove { }
        }

        public Task<IReadOnlyList<DesktopIconInfo>> GetIconsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DesktopIconInfo>>(Icons.ToList());

        public Task<bool> SetIconPositionAsync(
            string itemKey,
            string monitorId,
            PixelPoint position,
            CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<int> SetIconPositionsAsync(
            string monitorId,
            IReadOnlyList<DesktopIconMove> moves,
            CancellationToken cancellationToken = default) => Task.FromResult(moves.Count);

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeMonitorService : IMonitorService
    {
        private readonly MonitorDescriptor _monitor = new(
            MonitorId,
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1552),
            1.5,
            true);

        public event EventHandler? MonitorsChanged
        {
            add { }
            remove { }
        }

        public IReadOnlyList<MonitorDescriptor> GetMonitors() => new[] { _monitor };

        public MonitorDescriptor GetPrimaryMonitor() => _monitor;
    }
}
