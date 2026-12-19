using System.Runtime.InteropServices;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Infrastructure.Windows;

/// <summary>通过 EnumDisplayMonitors / GetMonitorInfo / GetDpiForMonitor 枚举显示器。</summary>
public sealed class MonitorService : IMonitorService
{
    private EventHandler? _monitorsChanged;

    public event EventHandler? MonitorsChanged
    {
        add => _monitorsChanged += value;
        remove => _monitorsChanged -= value;
    }

    public IReadOnlyList<MonitorDescriptor> GetMonitors()
    {
        var monitors = new List<MonitorDescriptor>();

        MonitorNativeMethods.EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (IntPtr hMonitor, IntPtr _, ref MonitorNativeMethods.NativeRect _, IntPtr _) =>
            {
                var info = new MonitorNativeMethods.MonitorInfoEx
                {
                    CbSize = Marshal.SizeOf<MonitorNativeMethods.MonitorInfoEx>(),
                    SzDevice = string.Empty
                };

                if (MonitorNativeMethods.GetMonitorInfoW(hMonitor, ref info))
                {
                    var dpiScale = 1.0;
                    if (MonitorNativeMethods.GetDpiForMonitor(hMonitor, 0, out uint dpiX, out uint _) == 0 && dpiX > 0)
                    {
                        dpiScale = dpiX / 96.0;
                    }

                    monitors.Add(new MonitorDescriptor(
                        info.SzDevice,
                        new PixelRect(
                            info.RcMonitor.Left,
                            info.RcMonitor.Top,
                            info.RcMonitor.Right - info.RcMonitor.Left,
                            info.RcMonitor.Bottom - info.RcMonitor.Top),
                        new PixelRect(
                            info.RcWork.Left,
                            info.RcWork.Top,
                            info.RcWork.Right - info.RcWork.Left,
                            info.RcWork.Bottom - info.RcWork.Top),
                        dpiScale,
                        (info.DwFlags & MonitorNativeMethods.MONITORINFOF_PRIMARY) != 0));
                }

                return true;
            },
            IntPtr.Zero);

        return monitors;
    }

    public MonitorDescriptor GetPrimaryMonitor()
    {
        var monitors = GetMonitors();
        return monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? monitors.First();
    }

    /// <summary>供后续显示器变化检测（M5.2）触发的通知入口。</summary>
    public void RaiseMonitorsChanged() => _monitorsChanged?.Invoke(this, EventArgs.Empty);
}
