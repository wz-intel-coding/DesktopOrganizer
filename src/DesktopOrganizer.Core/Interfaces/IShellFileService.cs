namespace DesktopOrganizer.Core.Interfaces;

/// <summary>Windows Shell 文件操作（打开、定位、重命名、删除到回收站）。</summary>
public interface IShellFileService
{
    void Open(string filePath);

    void OpenContainingFolder(string filePath);

    Task RenameAsync(string filePath, string newName, CancellationToken cancellationToken = default);

    Task DeleteToRecycleBinAsync(string filePath, CancellationToken cancellationToken = default);
}
