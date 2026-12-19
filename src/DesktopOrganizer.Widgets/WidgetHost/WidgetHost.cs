using System.Windows;
using System.Windows.Media;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace DesktopOrganizer.Widgets.Hosting;

/// <summary>
/// 小组件窗口宿主（M4.1）：创建一个 WidgetWindow，负责将 WidgetInstance 的相对物理像素位置 / 尺寸
/// 与 WPF 窗口 DIP 坐标互转，并在用户拖动 / 缩放结束后写回 WidgetInstance 并通知管理器持久化。
/// </summary>
public sealed class WidgetHost
{
    private readonly IMonitorService _monitorService;
    private readonly Action<WidgetInstance>? _boundsChanged;
    private readonly WidgetWindow _window;
    private readonly WidgetInstance _instance;
    private bool _positionLocked;

    public WidgetHost(
        WidgetInstance instance,
        FrameworkElement content,
        IMonitorService monitorService,
        Action<WidgetInstance>? boundsChanged = null)
    {
        _instance = instance ?? throw new ArgumentNullException(nameof(instance));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _boundsChanged = boundsChanged;
        _window = new WidgetWindow();
        _window.SetContent(content);
        _window.UserBoundsChanged += OnUserBoundsChanged;
        ApplyBoundsFromInstance(monitorService.GetMonitors());
    }

    public WidgetWindow Window => _window;

    public bool IsVisible => _window.IsVisible;

    public void SetPositionLocked(bool locked)
    {
        _positionLocked = locked;
        _window.IsLocked = locked;
    }

    public void ApplyBackgroundOpacity(double opacity) => _window.SetBackgroundOpacity(opacity);

    public void Show()
    {
        if (!_window.IsVisible)
        {
            _window.Show();
        }
    }

    public void Hide()
    {
        if (_window.IsVisible)
        {
            _window.Hide();
        }
    }

    /// <summary>按 WidgetInstance 的 MonitorId / X / Y / Width / Height 重新定位窗口（加载 / 恢复 / 钳制后调用）。</summary>
    public void ApplyBoundsFromInstance(IReadOnlyList<MonitorDescriptor>? monitors = null)
    {
        monitors ??= _monitorService.GetMonitors();
        var monitor = ResolveMonitor(monitors, _instance.MonitorId);
        var dpi = monitor?.DpiScale > 0 ? monitor.DpiScale : 1.0;
        var bounds = monitor?.Bounds ?? new PixelRect(0, 0, 1920, 1080);
        _window.Left = (bounds.X + _instance.X) / dpi;
        _window.Top = (bounds.Y + _instance.Y) / dpi;
        _window.Width = Math.Max(1, _instance.Width) / dpi;
        _window.Height = Math.Max(1, _instance.Height) / dpi;
    }

    public void Dispose()
    {
        try
        {
            _window.UserBoundsChanged -= OnUserBoundsChanged;
            _window.Close();
        }
        catch (Exception)
        {
            // 窗口已关闭忽略
        }
    }

    private void OnUserBoundsChanged(object? sender, EventArgs e)
    {
        if (_positionLocked)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        if (dpi <= 0)
        {
            dpi = 1.0;
        }

        var absoluteLeft = (int)Math.Round(_window.Left * dpi);
        var absoluteTop = (int)Math.Round(_window.Top * dpi);
        var width = Math.Max(1, (int)Math.Round(_window.Width * dpi));
        var height = Math.Max(1, (int)Math.Round(_window.Height * dpi));

        var monitors = _monitorService.GetMonitors();
        if (monitors.Count == 0)
        {
            return;
        }

        var center = new PixelPoint(absoluteLeft + width / 2, absoluteTop + height / 2);
        var monitor = DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, center)
                      ?? ResolveMonitor(monitors, _instance.MonitorId)
                      ?? monitors[0];
        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workRight = workLeft + monitor.WorkArea.Width;
        var workBottom = workTop + monitor.WorkArea.Height;

        width = Math.Min(width, monitor.WorkArea.Width);
        height = Math.Min(height, monitor.WorkArea.Height);
        var relativeLeft = Math.Clamp(absoluteLeft - monitor.Bounds.X, workLeft, Math.Max(workLeft, workRight - width));
        var relativeTop = Math.Clamp(absoluteTop - monitor.Bounds.Y, workTop, Math.Max(workTop, workBottom - height));

        _instance.MonitorId = monitor.MonitorId;
        _instance.X = relativeLeft;
        _instance.Y = relativeTop;
        _instance.Width = width;
        _instance.Height = height;

        // 被钳制时同步窗口位置
        ApplyBoundsFromInstance(monitors);
        _boundsChanged?.Invoke(_instance);
    }

    private static MonitorDescriptor? ResolveMonitor(IReadOnlyList<MonitorDescriptor> monitors, string monitorId) =>
        monitors.FirstOrDefault(monitor => string.Equals(monitor.MonitorId, monitorId, StringComparison.OrdinalIgnoreCase))
        ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary)
        ?? monitors.FirstOrDefault();
}
