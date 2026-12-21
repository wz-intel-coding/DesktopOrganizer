using System.Diagnostics;
using System.Text.Json;
using DesktopOrganizer.Wallpapers.Abstractions;
using DesktopOrganizer.Wallpapers.WallpaperEngine;

namespace Wallpapers.Tests;

public sealed class WallpaperEngineTests
{
    [Fact]
    public async Task Scan_ReadsProjectMetadataAndPreview_AndSkipsInvalidItems()
    {
        using var temp = new TempDirectory();
        var workshop = temp.Combine("workshop");
        CreateProject(workshop, "111", new
        {
            title = "Test Scene",
            type = "scene",
            file = "scene.json",
            preview = "preview.jpg",
            description = "scene description"
        }, withPreview: true);
        CreateProject(workshop, "222", new
        {
            title = "Test Video",
            type = "video",
            file = "video.mp4",
            preview = "missing.jpg"
        }, withPreview: false);
        Directory.CreateDirectory(Path.Combine(workshop, "333"));
        await File.WriteAllTextAsync(Path.Combine(workshop, "333", "project.json"), "{ invalid json");

        var provider = new WallpaperEngineProvider(workshopDirectories: new[] { workshop }, executablePath: "x");
        var items = await provider.ScanAsync();

        Assert.Equal(2, items.Count);
        var scene = items.Single(item => item.Id == "111");
        Assert.Equal("Test Scene", scene.Name);
        Assert.Equal("scene", scene.Type);
        Assert.Equal(WallpaperSource.WallpaperEngine, scene.Source);
        Assert.True(scene.IsInstalled);
        Assert.NotNull(scene.PreviewPath);
        Assert.True(File.Exists(scene.PreviewPath));
        Assert.Equal("scene description", scene.Description);
        Assert.Equal(Path.Combine(workshop, "111", "project.json"), scene.SourcePath);

        var video = items.Single(item => item.Id == "222");
        Assert.Equal("Test Video", video.Name);
        Assert.Null(video.PreviewPath);
    }

    [Fact]
    public async Task Scan_MergesLocalLibraryAndSteamWorkshop_LocalWinsOnDuplicateId()
    {
        using var temp = new TempDirectory();
        var localLibrary = temp.Combine("local-library");
        var workshop = temp.Combine("workshop");
        CreateProject(localLibrary, "111", new
        {
            title = "Local Scene",
            type = "scene",
            file = "scene.json",
            preview = "preview.jpg"
        }, withPreview: true);
        CreateProject(localLibrary, "333", new
        {
            title = "Local Only",
            type = "video",
            file = "video.mp4"
        }, withPreview: false);
        CreateProject(workshop, "111", new
        {
            title = "Steam Scene",
            type = "scene",
            file = "scene.json"
        }, withPreview: false);
        CreateProject(workshop, "222", new
        {
            title = "Steam Only",
            type = "video",
            file = "video.mp4"
        }, withPreview: false);

        var provider = new WallpaperEngineProvider(
            workshopDirectories: new[] { workshop },
            executablePath: "x",
            localLibraryDirectory: localLibrary);

        var scanDirectories = provider.ResolveScanDirectories();
        Assert.Equal([localLibrary, workshop], scanDirectories);

        var items = await provider.ScanAsync();

        Assert.Equal(3, items.Count);
        var duplicate = items.Single(item => item.Id == "111");
        Assert.Equal("Local Scene", duplicate.Name);
        Assert.Equal(Path.Combine(localLibrary, "111", "project.json"), duplicate.SourcePath);
        Assert.Contains(items, item => item.Id == "222" && item.Name == "Steam Only");
        Assert.Contains(items, item => item.Id == "333" && item.Name == "Local Only");
    }

    [Fact]
    public async Task Apply_InvokesWallpaperEngineCommandLine()
    {
        using var temp = new TempDirectory();
        var workshop = temp.Combine("workshop");
        CreateProject(workshop, "111", new
        {
            title = "Test Scene",
            type = "scene",
            file = "scene.json",
            preview = "preview.jpg"
        }, withPreview: true);
        var exePath = temp.Combine("wallpaper64.exe");
        await File.WriteAllTextAsync(exePath, "fake");
        ProcessStartInfo? captured = null;
        var provider = new WallpaperEngineProvider(
            workshopDirectories: new[] { workshop },
            executablePath: exePath,
            processStarter: info => captured = info);
        var item = (await provider.ScanAsync()).Single();

        await provider.ApplyAsync(item);

        Assert.NotNull(captured);
        Assert.Equal(exePath, captured!.FileName);
        Assert.Equal(
            ["-control", "openWallpaper", "-file", item.SourcePath],
            captured.ArgumentList.ToArray());
    }

    [Fact]
    public async Task Apply_ThrowsWhenExecutableMissingOrItemInvalid()
    {
        using var temp = new TempDirectory();
        var workshop = temp.Combine("workshop");
        CreateProject(workshop, "111", new
        {
            title = "Test Scene",
            type = "scene",
            file = "scene.json"
        }, withPreview: false);
        var provider = new WallpaperEngineProvider(
            workshopDirectories: new[] { workshop },
            executablePath: temp.Combine("missing.exe"));
        var item = (await provider.ScanAsync()).Single();

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.ApplyAsync(item));
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            provider.ApplyAsync(new WallpaperItem
            {
                Id = "gone",
                Name = "Gone",
                Source = WallpaperSource.WallpaperEngine,
                SourcePath = temp.Combine("missing", "project.json")
            }));
    }

    private static void CreateProject(string workshop, string id, object metadata, bool withPreview)
    {
        var dir = Path.Combine(workshop, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "project.json"), JsonSerializer.Serialize(metadata));
        if (withPreview)
        {
            File.WriteAllText(Path.Combine(dir, "preview.jpg"), "preview");
        }
    }
}
