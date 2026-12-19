using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>
/// 坐标换算：虚拟桌面全局物理像素 ↔ 相对所属显示器左上角的物理像素（见接口与数据设计第 2 节）。
/// </summary>
public static class DesktopCoordinateConverter
{
    public static PixelPoint ToMonitorRelative(MonitorDescriptor monitor, PixelPoint virtualDesktopPoint)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        return new PixelPoint(
            virtualDesktopPoint.X - monitor.Bounds.X,
            virtualDesktopPoint.Y - monitor.Bounds.Y);
    }

    public static PixelPoint ToVirtualDesktop(MonitorDescriptor monitor, PixelPoint monitorRelativePoint)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        return new PixelPoint(
            monitor.Bounds.X + monitorRelativePoint.X,
            monitor.Bounds.Y + monitorRelativePoint.Y);
    }

    /// <summary>查找包含指定虚拟桌面点的显示器；未命中时回退主显示器（没有主显示器时返回 null）。</summary>
    public static MonitorDescriptor? FindMonitorForVirtualPoint(
        IReadOnlyList<MonitorDescriptor> monitors,
        PixelPoint virtualPoint)
    {
        ArgumentNullException.ThrowIfNull(monitors);

        foreach (var monitor in monitors)
        {
            if (Contains(monitor.Bounds, virtualPoint))
            {
                return monitor;
            }
        }

        return monitors.FirstOrDefault(monitor => monitor.IsPrimary);
    }

    private static bool Contains(PixelRect rect, PixelPoint point) =>
        point.X >= rect.X &&
        point.X < rect.X + rect.Width &&
        point.Y >= rect.Y &&
        point.Y < rect.Y + rect.Height;
}
