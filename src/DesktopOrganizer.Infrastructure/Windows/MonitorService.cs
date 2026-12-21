using System.Runtime.InteropServices;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Infrastructure.Windows;

/// <summary>
/// 通过 EnumDisplayMonitors / GetMonitorInfo / GetDpiForMonitor 枚举显示器，
/// 并监听 WM_DISPLAYCHANGE / WM_SETTINGCHANGE（WorkArea）在显示器变化时触发 MonitorsChanged（M5.2）。
/// </summary>
public sealed class MonitorService : IMonitorService, IDisposable
{
    private readonly SynchronizationContext? _syncContext;
    private readonly DisplayChangeWatcher? _watcher;
    private readonly object _debounceLock = new();
    private System.Threading.Timer? _debounceTimer;
    private EventHandler? _monitorsChanged;
    private bool _disposed;

    public MonitorService()
    {
        _syncContext = SynchronizationContext.Current;
        try
        {
            _watcher = new DisplayChangeWatcher(ScheduleMonitorsChanged);
        }
        catch (Exception)
        {
            // 监听窗口创建失败时仍可正常枚举显示器（仅失去热插拔自动通知）
            _watcher = null;
        }
    }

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

    /// <summary>供显示器变化检测触发（也可用于测试 / 手动刷新）。</summary>
    public void RaiseMonitorsChanged() => _monitorsChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_debounceLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }

        _watcher?.Dispose();
    }

    private void ScheduleMonitorsChanged()
    {
        if (_disposed)
        {
            return;
        }

        // 显示器变化通常伴随多次系统广播：600ms 去抖后合并为一次刷新
        lock (_debounceLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new System.Threading.Timer(
                _ => RaiseOnContext(),
                null,
                TimeSpan.FromMilliseconds(600),
                Timeout.InfiniteTimeSpan);
        }
    }

    private void RaiseOnContext()
    {
        if (_disposed)
        {
            return;
        }

        if (_syncContext is not null)
        {
            _syncContext.Post(_ => RaiseMonitorsChanged(), null);
        }
        else
        {
            RaiseMonitorsChanged();
        }
    }
}

/// <summary>隐藏顶层窗口接收 WM_DISPLAYCHANGE / WM_SETTINGCHANGE 广播（消息专用窗口无法接收广播，故使用隐藏顶层窗口）。</summary>
internal sealed class DisplayChangeWatcher : IDisposable
{
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DISPLAYCHANGE = 0x007E;
    private const uint WM_DPICHANGED = 0x02E0;

    private readonly Action _onChanged;
    private readonly MonitorNativeMethods.WndProcDelegate _wndProc;
    private readonly IntPtr _originalWndProc;
    private readonly IntPtr _hwnd;

    public DisplayChangeWatcher(Action onChanged)
    {
        _onChanged = onChanged;
        _wndProc = WindowProc;
        _hwnd = MonitorNativeMethods.CreateWindowExW(
            0,
            "STATIC",
            "DesktopOrganizerDisplayWatcher",
            0,
            0,
            0,
            0,
            0,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException("创建显示器变化监听窗口失败。");
        }

        _originalWndProc = MonitorNativeMethods.SetWindowLongPtrW(
            _hwnd,
            MonitorNativeMethods.GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_wndProc));
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            MonitorNativeMethods.DestroyWindow(_hwnd);
        }
    }

    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED || (msg == WM_SETTINGCHANGE && IsRelevantSetting(lParam)))
        {
            try
            {
                _onChanged();
            }
            catch (Exception)
            {
                // 通知处理异常不影响窗口过程
            }
        }

        return _originalWndProc != IntPtr.Zero
            ? MonitorNativeMethods.CallWindowProcW(_originalWndProc, hWnd, msg, wParam, lParam)
            : IntPtr.Zero;
    }

    private static bool IsRelevantSetting(IntPtr lParam)
    {
        try
        {
            var area = Marshal.PtrToStringUni(lParam);
            return string.IsNullOrEmpty(area)
                   || area.Equals("WorkArea", StringComparison.OrdinalIgnoreCase)
                   || area.Equals("WindowMetrics", StringComparison.OrdinalIgnoreCase)
                   || area.Equals("Display", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
