using DesktopOrganizer.Infrastructure.Configuration;

namespace Core.Tests;

public sealed class FileSessionMarkerServiceTests : IDisposable
{
    private readonly TempTestDirectory _temp = new();

    [Fact]
    public async Task InitializeAsync_CreatesLockFile_WhenMissing()
    {
        var lockPath = _temp.Combine("cache", "session.lock");
        var service = new FileSessionMarkerService(lockPath);

        await service.InitializeAsync();

        Assert.True(File.Exists(lockPath));
        Assert.False(service.LastSessionCrashed);
        Assert.Null(service.PreviousSessionInfo);
        var content = await File.ReadAllTextAsync(lockPath);
        Assert.Contains("\"processId\"", content);
        Assert.Contains("\"startedAt\"", content);
    }

    [Fact]
    public async Task InitializeAsync_DetectsPreviousCrash_AndOverwritesMarker()
    {
        var lockPath = _temp.Combine("cache", "session.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
        await File.WriteAllTextAsync(lockPath, "previous-session-data");

        var service = new FileSessionMarkerService(lockPath);
        await service.InitializeAsync();

        Assert.True(service.LastSessionCrashed);
        Assert.Equal("previous-session-data", service.PreviousSessionInfo);
        var content = await File.ReadAllTextAsync(lockPath);
        Assert.Contains("\"processId\"", content);
        Assert.DoesNotContain("previous-session-data", content);

        await service.MarkCleanExitAsync();
        Assert.False(File.Exists(lockPath));

        var nextService = new FileSessionMarkerService(lockPath);
        await nextService.InitializeAsync();
        Assert.False(nextService.LastSessionCrashed);
        Assert.Null(nextService.PreviousSessionInfo);
        Assert.True(File.Exists(lockPath));
    }

    [Fact]
    public async Task MarkCleanExitAsync_IsSafe_WhenFileMissing()
    {
        var lockPath = _temp.Combine("cache", "session.lock");
        var service = new FileSessionMarkerService(lockPath);

        await service.MarkCleanExitAsync();

        Assert.False(File.Exists(lockPath));
    }

    public void Dispose() => _temp.Dispose();
}
