using DesktopOrganizer.Wallpapers.Abstractions;
using DesktopOrganizer.Wallpapers.Ddw;

namespace Wallpapers.Tests;

public sealed class DdwWallpaperProviderTests
{
    [Fact]
    public async Task Import_Scan_Apply_Remove_WorkEndToEnd()
    {
        using var temp = new TempDirectory();
        var sourceDir = temp.Combine("source");
        var libraryDir = temp.Combine("library");
        var cacheDir = temp.Combine("cache");
        Directory.CreateDirectory(sourceDir);
        var sourcePath = DdwTestArchive.CreateStandardTheme(sourceDir, "MyTheme.ddw");
        var wallpaperService = new FakeDesktopWallpaperService();
        var provider = new DdwWallpaperProvider(libraryDir, cacheDir, wallpaperService, new FakeLogger());

        var item = await provider.ImportAsync(sourcePath);

        Assert.Equal("MyTheme", item.Id);
        Assert.Equal("Test Theme", item.Name);
        Assert.Equal("DDW", item.Type);
        Assert.Equal(WallpaperSource.Ddw, item.Source);
        Assert.True(File.Exists(item.SourcePath));
        Assert.True(File.Exists(item.PreviewPath));

        var scanned = await provider.ScanAsync();
        var scannedItem = Assert.Single(scanned);
        Assert.Equal(item.Id, scannedItem.Id);
        Assert.Equal(item.SourcePath, scannedItem.SourcePath);

        // 10:00 属于白天时段（8 小时 2 张图 → 第 1 张，图片编号 3）
        var morning = await provider.ApplyAtAsync(item, new DateTime(2026, 12, 21, 10, 0, 0));
        Assert.Equal(DdwTimePeriod.Day, morning.Period);
        Assert.Equal(3, morning.ImageNumber);
        Assert.Equal(0, morning.SlotIndex);
        Assert.NotNull(wallpaperService.LastPath);
        Assert.True(File.Exists(wallpaperService.LastPath));
        Assert.Equal("IMG3", await File.ReadAllTextAsync(wallpaperService.LastPath!));

        // 16:00 仍属白天后段（第 2 张，图片编号 4）
        var afternoon = await provider.ApplyAtAsync(item, new DateTime(2026, 12, 21, 16, 0, 0));
        Assert.Equal(4, afternoon.ImageNumber);
        Assert.Equal("IMG4", await File.ReadAllTextAsync(wallpaperService.LastPath!));

        // 应用后预览图仍保留
        Assert.True(File.Exists(item.PreviewPath));

        await provider.RemoveAsync(item);

        Assert.False(File.Exists(item.SourcePath));
        Assert.False(File.Exists(item.PreviewPath));
        Assert.Empty(await provider.ScanAsync());
    }

    [Fact]
    public async Task Scan_SupportsSubfolderArchiveAndExtractedThemeFolder()
    {
        using var temp = new TempDirectory();
        var libraryDir = temp.Combine("library");
        Directory.CreateDirectory(libraryDir);
        var subFolder = Path.Combine(libraryDir, "SubTheme");
        Directory.CreateDirectory(subFolder);
        var nestedDdw = DdwTestArchive.CreateStandardTheme(subFolder, "NestedTheme.ddw");
        var extractedFolder = DdwTestArchive.CreateExtractedTheme(Path.Combine(libraryDir, "Extracted Theme"), "Extracted Theme");
        var wallpaperService = new FakeDesktopWallpaperService();
        var provider = new DdwWallpaperProvider(libraryDir, temp.Combine("cache"), wallpaperService, new FakeLogger());

        var items = await provider.ScanAsync();

        Assert.Equal(2, items.Count);
        var nested = items.Single(item => item.SourcePath == nestedDdw);
        Assert.Equal(Path.Combine("SubTheme", "NestedTheme"), nested.Id);
        Assert.True(File.Exists(nested.PreviewPath));
        var extracted = items.Single(item => item.SourcePath == extractedFolder);
        Assert.Equal("Extracted Theme", extracted.Id);
        Assert.Equal("Extracted Theme", extracted.Name);
        Assert.True(File.Exists(extracted.PreviewPath));

        // 解压主题文件夹直接按时间提取图片并设置壁纸
        var selection = await provider.ApplyAtAsync(extracted, new DateTime(2026, 12, 21, 10, 0, 0));
        Assert.Equal(3, selection.ImageNumber);
        Assert.NotNull(wallpaperService.LastPath);
        Assert.Equal("IMG3", await File.ReadAllTextAsync(wallpaperService.LastPath!));

        // 删除解压主题文件夹与子文件夹内的 .ddw 均生效
        await provider.RemoveAsync(extracted);
        Assert.False(Directory.Exists(extractedFolder));
        await provider.RemoveAsync(nested);
        Assert.False(File.Exists(nestedDdw));
        Assert.Empty(await provider.ScanAsync());
    }

    [Fact]
    public async Task Import_RejectsNonDdwOrInvalidFile()
    {
        using var temp = new TempDirectory();
        var provider = new DdwWallpaperProvider(
            temp.Combine("library"),
            temp.Combine("cache"),
            new FakeDesktopWallpaperService());

        var txtPath = temp.Combine("not-a-theme.txt");
        await File.WriteAllTextAsync(txtPath, "x");
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.ImportAsync(txtPath));

        var invalidDdw = temp.Combine("invalid.ddw");
        await File.WriteAllTextAsync(invalidDdw, "not a zip");
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.ImportAsync(invalidDdw));
    }

    [Fact]
    public async Task SelectAt_ReturnsSelectionForCurrentTimeWithoutTouchingDesktop()
    {
        using var temp = new TempDirectory();
        var sourceDir = temp.Combine("source");
        Directory.CreateDirectory(sourceDir);
        var sourcePath = DdwTestArchive.CreateStandardTheme(sourceDir);
        var wallpaperService = new FakeDesktopWallpaperService();
        var provider = new DdwWallpaperProvider(temp.Combine("library"), temp.Combine("cache"), wallpaperService);
        var item = await provider.ImportAsync(sourcePath);

        var selection = DdwWallpaperProvider.SelectAt(item, new DateTime(2026, 12, 21, 7, 0, 0));

        Assert.Equal(DdwTimePeriod.Sunrise, selection.Period);
        Assert.Equal(2, selection.ImageNumber);
        Assert.Null(wallpaperService.LastPath);
    }
}
