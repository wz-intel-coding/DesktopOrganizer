using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面图标宿主：枚举图标、读取位置、移动图标、控制图标可见性，并上报桌面变化。</summary>
public interface IDesktopIconHost
{
    Task<IReadOnlyList<DesktopIconInfo>> GetIconsAsync(CancellationToken cancellationToken = default);

    /// <summary>将指定文件图标移动到目标位置（相对所属显示器物理像素）。不移动文件。</summary>
    Task<bool> SetIconPositionAsync(string filePath, PixelPoint position, CancellationToken cancellationToken = default);

    /// <summary>设置指定图标的显示 / 隐藏（用于折叠分组、隐藏全部分组等，具体方式以 POC-6 结论为准）。</summary>
    Task SetIconsVisibleAsync(IReadOnlyCollection<string> filePaths, bool visible, CancellationToken cancellationToken = default);

    /// <summary>强制重新枚举桌面图标。</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);

    /// <summary>桌面图标新增 / 删除 / 重命名 / 移动或需全量刷新。</summary>
    event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged;

    /// <summary>Windows Explorer 重启或桌面 Shell 视图重建。</summary>
    event EventHandler? ShellRestarted;
}
