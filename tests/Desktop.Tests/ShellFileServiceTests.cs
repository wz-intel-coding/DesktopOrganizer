using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Desktop.ShellIntegration;

namespace Desktop.Tests;

public sealed class ShellFileServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly ShellFileService _service = new();

    public ShellFileServiceTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "DesktopOrganizer_ShellFileTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task RenameAsync_RenamesFileAndFolder()
    {
        var filePath = Path.Combine(_directory, "old.txt");
        await File.WriteAllTextAsync(filePath, "content");
        var folderPath = Path.Combine(_directory, "oldFolder");
        Directory.CreateDirectory(folderPath);

        await _service.RenameAsync(filePath, "new.txt");
        await _service.RenameAsync(folderPath, "newFolder");

        Assert.False(File.Exists(filePath));
        Assert.True(File.Exists(Path.Combine(_directory, "new.txt")));
        Assert.False(Directory.Exists(folderPath));
        Assert.True(Directory.Exists(Path.Combine(_directory, "newFolder")));
    }

    [Fact]
    public async Task RenameAsync_RejectsInvalidOrDuplicateNames()
    {
        var filePath = Path.Combine(_directory, "a.txt");
        await File.WriteAllTextAsync(filePath, "a");
        await File.WriteAllTextAsync(Path.Combine(_directory, "b.txt"), "b");

        await Assert.ThrowsAsync<ArgumentException>(() => _service.RenameAsync(filePath, "   "));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RenameAsync(filePath, "bad\\name"));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RenameAsync(filePath, ".."));
        await Assert.ThrowsAsync<IOException>(() => _service.RenameAsync(filePath, "b.txt"));
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _service.RenameAsync(Path.Combine(_directory, "missing.txt"), "x.txt"));

        // 重命名为相同名称应为空操作
        await _service.RenameAsync(filePath, "a.txt");
        Assert.True(File.Exists(filePath));
    }

    [Fact]
    public async Task DeleteToRecycleBinAsync_RemovesFileFromOriginalLocation()
    {
        var filePath = Path.Combine(_directory, "trash-me.txt");
        await File.WriteAllTextAsync(filePath, "x");

        await _service.DeleteToRecycleBinAsync(filePath);

        Assert.False(File.Exists(filePath));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    [Fact]
    public async Task Operations_RejectEmptyPathsAndMissingTargets()
    {
        Assert.Throws<ArgumentException>(() => _service.Open("   "));
        Assert.Throws<ArgumentException>(() => _service.OpenContainingFolder(""));
        Assert.Throws<FileNotFoundException>(() => _service.Open(Path.Combine(_directory, "missing.txt")));
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _service.DeleteToRecycleBinAsync(Path.Combine(_directory, "missing.txt")));
    }

    [Fact]
    public async Task Operations_RejectVirtualIconKeys()
    {
        // M5-1：DesktopItems.FilePath 可能承载系统虚拟图标的 shell: 标识，文件操作必须明确拒绝
        var virtualKey = DesktopIconInfo.VirtualKeyPrefix + "recycle";
        Assert.Throws<NotSupportedException>(() => _service.Open(virtualKey));
        Assert.Throws<NotSupportedException>(() => _service.OpenContainingFolder(virtualKey));
        await Assert.ThrowsAsync<NotSupportedException>(() => _service.RenameAsync(virtualKey, "new.txt"));
        await Assert.ThrowsAsync<NotSupportedException>(() => _service.DeleteToRecycleBinAsync(virtualKey));
    }
}
