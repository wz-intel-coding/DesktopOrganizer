using System.Runtime.InteropServices;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace DesktopOrganizer.Desktop.ShellIntegration;

/// <summary>
/// 方案 A′ 的桌面图标宿主实现：通过 IShellWindows / IShellBrowser / IFolderView2 / IShellItem 枚举与移动原生桌面图标。
/// 只读 + 移动图标位置 + 挂载自身窗口，不反向写桌面壳层；所有 Shell COM 调用在 UI 线程执行。
/// 通过低频轮询桌面图标快照检测拖动结束、桌面文件增删改名与 Explorer 重启。
/// </summary>
public sealed class ShellDesktopIconHost : IDesktopIconHost, IDisposable
{
    private readonly IMonitorService _monitorService;
    private readonly IAppLogger? _logger;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _watchTimer;
    private readonly Dictionary<string, PendingSelfMove> _pendingSelfMoves = new(StringComparer.OrdinalIgnoreCase);
    private DesktopShellSession? _session;
    private IntPtr _lastDefView;
    private Dictionary<string, DesktopIconInfo>? _lastSnapshot;
    private bool _disposed;

    public event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged;

    public event EventHandler? ShellRestarted;

    public ShellDesktopIconHost(IMonitorService monitorService, IAppLogger? logger = null)
    {
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _logger = logger;
        _dispatcher = Dispatcher.CurrentDispatcher;

        _lastDefView = DesktopShellSession.FindDefView();
        _watchTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(1200)
        };
        _watchTimer.Tick += OnWatchTick;
        _watchTimer.Start();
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

            bool moved = false;
            for (int attempt = 0; attempt < 2 && !moved; attempt++)
            {
                try
                {
                    int hr = GetSession().MoveItemByFilePath(filePath, viewPoint);
                    moved = hr == 0;
                    if (!moved)
                    {
                        if (attempt == 1)
                        {
                            _logger?.Debug($"SetIconPositionAsync 返回 0x{hr:X8}，路径：{filePath}");
                        }

                        ResetSession();
                    }
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException)
                {
                    ResetSession();
                    if (attempt == 1)
                    {
                        _logger?.Warn($"SetIconPositionAsync 失败：{ex.Message}");
                    }
                }
            }

            if (moved)
            {
                // 记录本次程序自身移动的目标位置：Shell 位置更新可能滞后于调用返回，
                // 若下一次轮询才看到变化，据此识别为自身移动而不是用户拖动（D-9 折叠释放时尤为关键）
                _pendingSelfMoves[filePath] = new PendingSelfMove(monitorId, position, DateTime.UtcNow.AddSeconds(3));
                // 立即刷新基线快照，尽量让自身移动不进入下一次轮询的变化比较
                _lastSnapshot = CaptureSnapshot(ReadIcons(CancellationToken.None));
            }

            return moved;
        });
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            _lastSnapshot = CaptureSnapshot(ReadIcons(cancellationToken));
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
        _watchTimer.Stop();
        _watchTimer.Tick -= OnWatchTick;
        ResetSession();
    }

    private DesktopShellSession GetSession() => _session ??= DesktopShellSession.Open();

    private void ResetSession()
    {
        var session = _session;
        _session = null;
        try
        {
            session?.Dispose();
        }
        catch (Exception)
        {
            // 释放失败忽略
        }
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
            var items = GetSession().EnumerateItems();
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
            ResetSession();
            _logger?.Debug($"ReadIcons 失败（已重置桌面 Shell 会话）：{ex.Message}");
            return Array.Empty<DesktopIconInfo>();
        }
    }

    private void OnWatchTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var currentDefView = DesktopShellSession.FindDefView();
        if (currentDefView != _lastDefView)
        {
            var previous = _lastDefView;
            _lastDefView = currentDefView;
            ResetSession();
            _lastSnapshot = null;
            _logger?.Warn($"检测到桌面壳层变化（Explorer 重启或重建）：old=0x{previous:X} new=0x{currentDefView:X}");
            ShellRestarted?.Invoke(this, EventArgs.Empty);
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs { Kind = DesktopChangeKind.Refreshed });
            return;
        }

        PollIconChanges();
    }

    private void PollIconChanges()
    {
        var icons = ReadIcons(CancellationToken.None);
        if (icons.Count == 0)
        {
            return;
        }

        var current = CaptureSnapshot(icons);
        var previous = _lastSnapshot;
        _lastSnapshot = current;
        if (previous is null)
        {
            return;
        }

        if (_pendingSelfMoves.Count > 0)
        {
            var now = DateTime.UtcNow;
            foreach (var expired in _pendingSelfMoves.Where(pair => pair.Value.ExpiresUtc < now).Select(pair => pair.Key).ToList())
            {
                _pendingSelfMoves.Remove(expired);
            }
        }

        foreach (var pair in current)
        {
            if (!previous.TryGetValue(pair.Key, out var oldIcon))
            {
                continue;
            }

            var newIcon = pair.Value;
            if (oldIcon.X != newIcon.X || oldIcon.Y != newIcon.Y ||
                !string.Equals(oldIcon.MonitorId, newIcon.MonitorId, StringComparison.OrdinalIgnoreCase))
            {
                if (IsSelfMove(newIcon))
                {
                    continue;
                }

                IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
                {
                    Kind = DesktopChangeKind.Moved,
                    FilePath = newIcon.FilePath
                });
            }
        }

        var removed = previous.Keys.Where(path => !current.ContainsKey(path)).ToList();
        var added = current.Keys.Where(path => !previous.ContainsKey(path)).ToList();

        // 重命名配对：图标位置未变的一对移除 / 新增视为重命名
        var renamedAdded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renamedRemoved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var oldPath in removed)
        {
            var oldIcon = previous[oldPath];
            var match = added.FirstOrDefault(newPath =>
                !renamedAdded.Contains(newPath) &&
                current[newPath].X == oldIcon.X &&
                current[newPath].Y == oldIcon.Y &&
                string.Equals(current[newPath].MonitorId, oldIcon.MonitorId, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                continue;
            }

            renamedAdded.Add(match);
            renamedRemoved.Add(oldPath);
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Renamed,
                OldFilePath = oldPath,
                FilePath = match
            });
        }

        foreach (var path in removed.Where(path => !renamedRemoved.Contains(path)))
        {
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Removed,
                FilePath = path
            });
        }

        foreach (var path in added.Where(path => !renamedAdded.Contains(path)))
        {
            IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
            {
                Kind = DesktopChangeKind.Added,
                FilePath = path
            });
        }
    }

    /// <summary>判断图标的本次位置变化是否正是本程序 SetIconPositionAsync 请求的目标位置。</summary>
    private bool IsSelfMove(DesktopIconInfo icon)
    {
        if (string.IsNullOrWhiteSpace(icon.FilePath) ||
            !_pendingSelfMoves.TryGetValue(icon.FilePath, out var pending))
        {
            return false;
        }

        _pendingSelfMoves.Remove(icon.FilePath);
        return string.Equals(pending.MonitorId, icon.MonitorId, StringComparison.OrdinalIgnoreCase) &&
               pending.Position.X == icon.X &&
               pending.Position.Y == icon.Y;
    }

    private static Dictionary<string, DesktopIconInfo> CaptureSnapshot(IReadOnlyList<DesktopIconInfo> icons)
    {
        var snapshot = new Dictionary<string, DesktopIconInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in icons)
        {
            if (!string.IsNullOrWhiteSpace(icon.FilePath))
            {
                snapshot[icon.FilePath] = icon;
            }
        }

        return snapshot;
    }

    private Task<T> RunOnUiThreadAsync<T>(Func<T> action)
    {
        if (_dispatcher.CheckAccess())
        {
            return Task.FromResult(action());
        }

        return _dispatcher.InvokeAsync(action).Task;
    }

    private readonly record struct PendingSelfMove(string MonitorId, PixelPoint Position, DateTime ExpiresUtc);
}
