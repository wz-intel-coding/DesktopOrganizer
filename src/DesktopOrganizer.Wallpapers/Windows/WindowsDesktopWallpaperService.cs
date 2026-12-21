using System.Runtime.InteropServices;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Wallpapers.Abstractions;

namespace DesktopOrganizer.Wallpapers.Windows;

/// <summary>
/// 使用 Windows 官方 <c>IDesktopWallpaper</c> COM 接口设置 / 读取桌面壁纸（支持指定显示器 monitorId）。
/// COM 调用失败时回退到 <c>SystemParametersInfo(SPI_SETDESKWALLPAPER)</c>，确保静态壁纸仍可设置。
/// </summary>
public sealed class WindowsDesktopWallpaperService : IDesktopWallpaperService
{
    private const uint SpiSetDeskWallpaper = 0x0014;
    private const uint SpifUpdateIniFile = 0x01;
    private const uint SpifSendChange = 0x02;

    private readonly IAppLogger? _logger;

    public WindowsDesktopWallpaperService(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public void SetWallpaper(string imagePath, string? monitorId = null)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            throw new ArgumentException("壁纸图片路径不能为空。", nameof(imagePath));
        }

        if (!File.Exists(imagePath))
        {
            throw new FileNotFoundException("壁纸图片不存在。", imagePath);
        }

        try
        {
            var desktopWallpaper = (IDesktopWallpaper)new DesktopWallpaper();
            try
            {
                desktopWallpaper.SetWallpaper(monitorId, imagePath);
            }
            finally
            {
                Marshal.FinalReleaseComObject(desktopWallpaper);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or PlatformNotSupportedException)
        {
            _logger?.Warn($"IDesktopWallpaper 设置壁纸失败，回退到 SystemParametersInfo：{ex.Message}");
            if (!SystemParametersInfoW(SpiSetDeskWallpaper, 0, imagePath, SpifUpdateIniFile | SpifSendChange))
            {
                throw new InvalidOperationException("设置 Windows 桌面壁纸失败。", ex);
            }
        }
    }

    public string? GetWallpaper(string? monitorId = null)
    {
        try
        {
            var desktopWallpaper = (IDesktopWallpaper)new DesktopWallpaper();
            try
            {
                var path = desktopWallpaper.GetWallpaper(monitorId);
                return string.IsNullOrWhiteSpace(path) ? null : path;
            }
            finally
            {
                Marshal.FinalReleaseComObject(desktopWallpaper);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or PlatformNotSupportedException)
        {
            _logger?.Debug($"读取当前桌面壁纸失败：{ex.Message}");
            return null;
        }
    }

    [ComImport]
    [Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaper
    {
    }

    /// <summary>IDesktopWallpaper 仅声明本模块用到的前两个方法（vtable 顺序与系统接口一致）。</summary>
    [ComImport]
    [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper(
            [MarshalAs(UnmanagedType.LPWStr)] string? monitorID,
            [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);

        [return: MarshalAs(UnmanagedType.LPWStr)]
        string? GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, string pvParam, uint fWinIni);
}
