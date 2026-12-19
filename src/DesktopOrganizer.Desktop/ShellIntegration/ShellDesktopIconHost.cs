using System.Runtime.InteropServices;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace DesktopOrganizer.Desktop.ShellIntegration;

/// <summary>
/// 方案 A′ 的桌面图标宿主实现：通过 IShellWindows / IShellBrowser / IFolderView2 / IShellItem 枚举与移动原生桌面图标。
/// 只读 + 挂载自身窗口，不反向写桌面壳层；所有 Shell COM 调用在 UI 线程执行。
/// </summary>
public sealed class ShellDesktopIconHost : IDesktopIconHost, IDisposable
{
    private readonly IMonitorService _monitorService;
    private readonly IAppLogger? _logger;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _shellWatchTimer;
    private IntPtr _lastDefView;
    private bool _disposed;

    public event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged;

    public event EventHandler? ShellRestarted;

    public ShellDesktopIconHost(IMonitorService monitorService, IAppLogger? logger = null)
    {
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _logger = logger;
        _dispatcher = Dispatcher.CurrentDispatcher;

        _lastDefView = DesktopShellSession.FindDefView();
        _shellWatchTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(700)
        };
        _shellWatchTimer.Tick += OnShellWatchTick;
        _shellWatchTimer.Start();
    }

    public Task<IReadOnlyList<DesktopIconInfo>> GetIconsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() => ReadIcons(cancellationToken));
    }

    public Task<bool> SetIconPositionAsync(
        string filePath,
        string monitorId,
        PixelPoint position,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(monitorId))
            {
                return false;
            }

            var monitor = _monitorService.GetMonitors()
                .FirstOrDefault(item => string.Equals(item.MonitorId, monitorId, StringComparison.OrdinalIgnoreCase));
            if (monitor is null)
            {
                _logger?.Warn($"SetIconPositionAsync: 未找到显示器 {monitorId}");
                return false;
            }

            if (!DesktopShellSession.TryGetListViewOrigin(out var viewOrigin))
            {
                _logger?.Warn("SetIconPositionAsync: 未找到桌面图标视图");
                return false;
            }

            var globalPoint = DesktopCoordinateConverter.ToVirtualDesktop(monitor, position);
            var viewPoint = new POINT
            {
                X = globalPoint.X - viewOrigin.X,
                Y = globalPoint.Y - viewOrigin.Y
            };

            try
            {
                using var session = DesktopShellSession.Open();
                int hr = session.MoveItemByFilePath(filePath, viewPoint);
                if (hr != 0)
                {
                    _logger?.Debug($"SetIconPositionAsync 返回 0x{hr:X8}，路径：{filePath}");
                }

                return hr == 0;
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                _logger?.Warn($"SetIconPositionAsync 失败：{ex.Message}");
                return false;
            }
        });
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            _ = ReadIcons(cancellationToken);
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs { Kind = DesktopChangeKind.Refreshed });
            return true;
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shellWatchTimer.Stop();
        _shellWatchTimer.Tick -= OnShellWatchTick;
    }

    private IReadOnlyList<DesktopIconInfo> ReadIcons(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var monitors = _monitorService.GetMonitors();
        if (monitors.Count == 0)
        {
            return Array.Empty<DesktopIconInfo>();
        }

        if (!DesktopShellSession.TryGetListViewOrigin(out var viewOrigin))
        {
            return Array.Empty<DesktopIconInfo>();
        }

        try
        {
            using var session = DesktopShellSession.Open();
            var items = session.EnumerateItems();
            var result = new List<DesktopIconInfo>(items.Count);

            foreach (var item in items)
            {
                var cellTopLeftGlobal = new PixelPoint(
                    viewOrigin.X + item.Position.X,
                    viewOrigin.Y + item.Position.Y);
                var centerGlobal = new PixelPoint(
                    cellTopLeftGlobal.X + item.CellWidth / 2,
                    cellTopLeftGlobal.Y + item.CellHeight / 2);
                var monitor = DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, centerGlobal) ?? monitors[0];
                var relative = DesktopCoordinateConverter.ToMonitorRelative(monitor, cellTopLeftGlobal);

                result.Add(new DesktopIconInfo
                {
                    FilePath = item.FilePath,
                    DisplayName = item.DisplayName,
                    IsFolder = item.IsFolder,
                    MonitorId = monitor.MonitorId,
                    X = relative.X,
                    Y = relative.Y,
                    Width = item.CellWidth,
                    Height = item.CellHeight
                });
            }

            return result;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            _logger?.Debug($"ReadIcons 失败：{ex.Message}");
            return Array.Empty<DesktopIconInfo>();
        }
    }

    private void OnShellWatchTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var current = DesktopShellSession.FindDefView();
        if (current == _lastDefView)
        {
            return;
        }

        var previous = _lastDefView;
        _lastDefView = current;
        _logger?.Warn($"检测到桌面壳层变化（Explorer 重启或重建）：old=0x{previous:X} new=0x{current:X}");
        ShellRestarted?.Invoke(this, EventArgs.Empty);
        IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs { Kind = DesktopChangeKind.Refreshed });
    }

    private Task<T> RunOnUiThreadAsync<T>(Func<T> action)
    {
        if (_dispatcher.CheckAccess())
        {
            return Task.FromResult(action());
        }

        return _dispatcher.InvokeAsync(action).Task;
    }
}
