namespace DesktopOrganizer.Core.Models;

/// <summary>显示器描述（运行时信息，不落库）。</summary>
/// <param name="MonitorId">显示设备名，例如 \\.\DISPLAY1。</param>
/// <param name="Bounds">虚拟桌面全局物理像素矩形。</param>
/// <param name="WorkArea">工作区物理像素矩形（全局坐标）。</param>
/// <param name="DpiScale">DPI 缩放比例。</param>
/// <param name="IsPrimary">是否主显示器。</param>
public sealed record MonitorDescriptor(
    string MonitorId,
    PixelRect Bounds,
    PixelRect WorkArea,
    double DpiScale,
    bool IsPrimary);
