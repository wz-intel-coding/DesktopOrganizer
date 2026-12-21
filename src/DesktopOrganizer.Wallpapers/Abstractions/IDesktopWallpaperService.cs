namespace DesktopOrganizer.Wallpapers.Abstractions;

/// <summary>Windows 桌面壁纸设置服务（M6.1：封装官方 IDesktopWallpaper 接口，可指定显示器）。</summary>
public interface IDesktopWallpaperService
{
    /// <summary>设置桌面壁纸图片；monitorId 为 null 时应用到全部显示器。</summary>
    void SetWallpaper(string imagePath, string? monitorId = null);

    /// <summary>读取当前桌面壁纸路径（读取失败返回 null）。</summary>
    string? GetWallpaper(string? monitorId = null);
}
