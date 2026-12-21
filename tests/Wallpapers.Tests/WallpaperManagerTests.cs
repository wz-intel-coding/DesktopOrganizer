using DesktopOrganizer.Wallpapers;
using DesktopOrganizer.Wallpapers.Ddw;
using DesktopOrganizer.Wallpapers.WallpaperEngine;

namespace Wallpapers.Tests;

public sealed class WallpaperManagerTests
{
    [Fact]
    public async Task ApplyDdw_PersistsState_RestoresOnRestart_AndRemovesTheme()
    {
        using var temp = new TempDirectory();
        var sourceDir = temp.Combine("source");
        var libraryDir = temp.Combine("library");
        var cacheDir = temp.Combine("cache");
        var statePath = temp.Combine("state.json");
        Directory.CreateDirectory(sourceDir);
        var sourcePath = DdwTestArchive.CreateStandardTheme(sourceDir, "PersistTheme.ddw");
        var wallpaperService = new FakeDesktopWallpaperService();

        var manager = CreateManager(libraryDir, cacheDir, statePath, wallpaperService);
        try
        {
            var imported = await manager.ImportDdwAsync(sourcePath);
            await manager.ApplyAsync(imported);

            Assert.NotNull(manager.ActiveItem);
            Assert.Equal("PersistTheme", manager.ActiveItem!.Id);
            Assert.False(string.IsNullOrWhiteSpace(manager.ActiveDdwSelectionText));
            Assert.True(File.Exists(statePath));
            Assert.NotNull(wallpaperService.LastPath);

            // 模拟应用重启：新管理器根据状态文件恢复 DDW 主题并重新设置壁纸
            var wallpaperService2 = new FakeDesktopWallpaperService();
            using var restoredManager = CreateManager(libraryDir, cacheDir, statePath, wallpaperService2);
            await restoredManager.RestoreActiveAsync();

            Assert.NotNull(restoredManager.ActiveItem);
            Assert.Equal("PersistTheme", restoredManager.ActiveItem!.Id);
            Assert.NotNull(wallpaperService2.LastPath);
            Assert.True(File.Exists(wallpaperService2.LastPath));

            // 删除当前激活主题：清理归属与状态文件
            await manager.RemoveDdwAsync(imported);
            Assert.Null(manager.ActiveItem);
            Assert.False(File.Exists(statePath));
            Assert.Empty(await manager.ScanAsync());
        }
        finally
        {
            manager.Dispose();
        }
    }

    [Fact]
    public async Task Dispose_ClearsStateChangedSubscribers()
    {
        using var temp = new TempDirectory();
        var sourceDir = temp.Combine("source");
        var libraryDir = temp.Combine("library");
        var cacheDir = temp.Combine("cache");
        var statePath = temp.Combine("state.json");
        Directory.CreateDirectory(sourceDir);
        var sourcePath = DdwTestArchive.CreateStandardTheme(sourceDir, "DisposeTheme.ddw");
        var wallpaperService = new FakeDesktopWallpaperService();

        var manager = CreateManager(libraryDir, cacheDir, statePath, wallpaperService);
        var raisedCount = 0;
        manager.StateChanged += (_, _) => raisedCount++;

        var imported = await manager.ImportDdwAsync(sourcePath);
        Assert.Equal(1, raisedCount);

        manager.Dispose();
        await manager.ApplyAsync(imported);

        Assert.Equal(1, raisedCount);
    }

    [Fact]
    public async Task RestoreActive_ClearsMissingThemeState()
    {
        using var temp = new TempDirectory();
        var libraryDir = temp.Combine("library");
        var cacheDir = temp.Combine("cache");
        var statePath = temp.Combine("state.json");
        await File.WriteAllTextAsync(statePath, """{ "Source": "Ddw", "Id": "MissingTheme" }""");
        var wallpaperService = new FakeDesktopWallpaperService();
        using var manager = CreateManager(libraryDir, cacheDir, statePath, wallpaperService);

        await manager.RestoreActiveAsync();

        Assert.Null(manager.ActiveItem);
        Assert.Null(wallpaperService.LastPath);
        Assert.False(File.Exists(statePath));
    }

    private static WallpaperManager CreateManager(
        string libraryDir,
        string cacheDir,
        string statePath,
        FakeDesktopWallpaperService wallpaperService)
    {
        var ddwProvider = new DdwWallpaperProvider(libraryDir, cacheDir, wallpaperService);
        var engineProvider = new WallpaperEngineProvider(
            workshopDirectories: Array.Empty<string>(),
            executablePath: "x");
        return new WallpaperManager(ddwProvider, engineProvider, statePath);
    }
}
