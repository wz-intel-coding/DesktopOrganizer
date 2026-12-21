using System.IO.Compression;
using System.Text;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Wallpapers.Abstractions;

namespace Wallpapers.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "DesktopOrganizer_WallpaperTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (Exception)
        {
            // 测试清理失败忽略
        }
    }
}

internal sealed class FakeDesktopWallpaperService : IDesktopWallpaperService
{
    public List<(string Path, string? MonitorId)> Calls { get; } = [];

    public string? LastPath { get; private set; }

    public string? LastMonitorId { get; private set; }

    public void SetWallpaper(string imagePath, string? monitorId = null)
    {
        Calls.Add((imagePath, monitorId));
        LastPath = imagePath;
        LastMonitorId = monitorId;
    }

    public string? GetWallpaper(string? monitorId = null) => LastPath;
}

internal sealed class FakeLogger : IAppLogger
{
    public List<string> Messages { get; } = [];

    public void Trace(string message) { }

    public void Debug(string message) { }

    public void Info(string message) => Messages.Add(message);

    public void Warn(string message) => Messages.Add(message);

    public void Error(string message, Exception? exception = null) => Messages.Add(message);
}

internal static class DdwTestArchive
{
    public static string Create(
        string directory,
        string fileName,
        string metadataFileName,
        string metadataJson,
        params (string EntryName, string Content)[] images)
    {
        var path = Path.Combine(directory, fileName);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        AddEntry(archive, metadataFileName, metadataJson);
        foreach (var (entryName, content) in images)
        {
            AddEntry(archive, entryName, content);
        }

        return path;
    }

    public static string CreateStandardTheme(string directory, string fileName = "TestTheme.ddw")
    {
        const string json = """
            {
              "imageFilename": "wall_*.jpeg",
              "displayName": "Test Theme",
              "imageCredits": "Unit Test",
              "sunriseImageList": [2],
              "dayImageList": [3, 4],
              "sunsetImageList": [5],
              "nightImageList": [1]
            }
            """;
        return Create(
            directory,
            fileName,
            "theme.json",
            json,
            ("wall_1.jpeg", "IMG1"),
            ("wall_2.jpeg", "IMG2"),
            ("wall_3.jpeg", "IMG3"),
            ("wall_4.jpeg", "IMG4"),
            ("wall_5.jpeg", "IMG5"));
    }

    public static string CreateExtractedTheme(string directory, string? displayName = null)
    {
        Directory.CreateDirectory(directory);
        var json = $$"""
            {
              "imageFilename": "wall_*.jpeg",
              "displayName": "{{displayName ?? "Extracted Theme"}}",
              "imageCredits": "Unit Test",
              "sunriseImageList": [2],
              "dayImageList": [3, 4],
              "sunsetImageList": [5],
              "nightImageList": [1]
            }
            """;
        File.WriteAllText(Path.Combine(directory, "theme.json"), json);
        for (var index = 1; index <= 5; index++)
        {
            File.WriteAllText(Path.Combine(directory, $"wall_{index}.jpeg"), $"IMG{index}");
        }

        return directory;
    }

    private static void AddEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }
}
