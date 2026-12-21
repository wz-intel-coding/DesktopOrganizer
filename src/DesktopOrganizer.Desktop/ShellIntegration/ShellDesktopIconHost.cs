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
    private readonly Dictionary<string, List<PendingSelfMove>> _pendingSelfMoves = new(StringComparer.OrdinalIgnoreCase);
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
        string itemKey,
        string monitorId,
        PixelPoint position,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            if (string.IsNullOrWhiteSpace(itemKey))
            {
                return false;
            }

            var monitor = ResolveMonitor(monitorId, "SetIconPositionAsync");
            if (monitor is null)
            {
                return false;
            }

            var moved = MoveIconCore(itemKey, monitor, position);
            if (moved)
            {
                // 立即刷新基线快照，尽量让自身移动不进入下一次轮询的变化比较
                _lastSnapshot = CaptureSnapshot(ReadIcons(CancellationToken.None));
            }

            return moved;
        });
    }

    public Task<int> SetIconPositionsAsync(
        string monitorId,
        IReadOnlyList<DesktopIconMove> moves,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            if (string.IsNullOrWhiteSpace(monitorId) || moves is null || moves.Count == 0)
            {
                return 0;
            }

            var monitor = ResolveMonitor(monitorId, "SetIconPositionsAsync");
            if (monitor is null)
            {
                return 0;
            }

            var movedCount = 0;
            foreach (var move in moves)
            {
                if (string.IsNullOrWhiteSpace(move.ItemKey))
                {
                    continue;
                }

                if (MoveIconCore(move.ItemKey, monitor, move.Position))
                {
                    movedCount++;
                }
            }

            if (movedCount > 0)
            {
                // 批量移动后只枚举一次桌面刷新基线快照，避免拖动实时跟随期间重复枚举全部图标
                _lastSnapshot = CaptureSnapshot(ReadIcons(CancellationToken.None));
            }

            return movedCount;
        });
    }

    private MonitorDescriptor? ResolveMonitor(string monitorId, string caller)
    {
        if (string.IsNullOrWhiteSpace(monitorId))
        {
            return null;
        }

        var monitor = _monitorService.GetMonitors()
            .FirstOrDefault(item => string.Equals(item.MonitorId, monitorId, StringComparison.OrdinalIgnoreCase));
        if (monitor is null)
        {
            _logger?.Warn($"{caller}: 未找到显示器 {monitorId}");
        }

        return monitor;
    }

    private bool MoveIconCore(string itemKey, MonitorDescriptor monitor, PixelPoint position)
    {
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
                int hr = GetSession().MoveItemByKey(itemKey, viewPoint);
                moved = hr == 0;
                if (!moved)
                {
                    if (attempt == 1)
                    {
                        _logger?.Debug($"SetIconPositionAsync 返回 0x{hr:X8}，图标：{itemKey}");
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
            // 若下一次轮询才看到变化，据此识别为自身移动而不是用户拖动（D-9 折叠释放 / 拖动实时跟随尤为关键）。
            // 拖动实时跟随会连续多次移动同一图标，因此保留最近目标序列，避免中间位置被误判为用户拖动。
            if (!_pendingSelfMoves.TryGetValue(itemKey, out var targets))
            {
                targets = new List<PendingSelfMove>();
                _pendingSelfMoves[itemKey] = targets;
            }

            targets.Add(new PendingSelfMove(monitor.MonitorId, position, DateTime.UtcNow.AddSeconds(3)));
        }

        return moved;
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
            // IFolderView2.GetSpacing 返回的是主显示器 DPI 下的单元格间距；多显示器不同 DPI 时，
            // 其它显示器上的图标实际吸附到按该显示器 DPI 缩放后的网格（如主屏 150% 为 115×117，副屏 100% 为 77×78）。
            var primaryScale = monitors.FirstOrDefault(monitor => monitor.IsPrimary)?.DpiScale ?? 1.0;
            if (primaryScale <= 0)
            {
                primaryScale = 1.0;
            }

            foreach (var item in items)
            {
                var cellTopLeftGlobal = new PixelPoint(
                    viewOrigin.X + item.Position.X,
                    viewOrigin.Y + item.Position.Y);
                var monitor = DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, cellTopLeftGlobal) ?? monitors[0];
                var relative = DesktopCoordinateConverter.ToMonitorRelative(monitor, cellTopLeftGlobal);
                var monitorScale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
                var cellWidth = Math.Max(1, (int)Math.Round(item.CellWidth * monitorScale / primaryScale));
                var cellHeight = Math.Max(1, (int)Math.Round(item.CellHeight * monitorScale / primaryScale));

                result.Add(new DesktopIconInfo
                {
                    FilePath = item.FilePath,
                    ItemKey = item.ItemKey,
                    DisplayName = item.DisplayName,
                    IsFolder = item.IsFolder,
                    MonitorId = monitor.MonitorId,
                    X = relative.X,
                    Y = relative.Y,
                    Width = cellWidth,
                    Height = cellHeight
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
            foreach (var pair in _pendingSelfMoves.ToList())
            {
                pair.Value.RemoveAll(pending => pending.ExpiresUtc < now);
                if (pair.Value.Count == 0)
                {
                    _pendingSelfMoves.Remove(pair.Key);
                }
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
                if (!string.Equals(oldIcon.MonitorId, newIcon.MonitorId, StringComparison.OrdinalIgnoreCase))
                {
                    var monitors = _monitorService.GetMonitors();
                    var oldMonitorExists = monitors.Any(monitor =>
                        string.Equals(monitor.MonitorId, oldIcon.MonitorId, StringComparison.OrdinalIgnoreCase));
                    if (!oldMonitorExists)
                    {
                        // 原显示器已断开，系统自动把图标搬到其它显示器：不视为用户拖动，交由 MonitorsChanged 处理
                        continue;
                    }
                }

                if (IsSelfMove(newIcon))
                {
                    continue;
                }

                IconsChanged?.Invoke(this, new DesktopIconsChangedEventArgs
                {
                    Kind = DesktopChangeKind.Moved,
                    FilePath = newIcon.Key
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
        if (string.IsNullOrWhiteSpace(icon.Key) ||
            !_pendingSelfMoves.TryGetValue(icon.Key, out var targets))
        {
            return false;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            var pending = targets[i];
            if (!string.Equals(pending.MonitorId, icon.MonitorId, StringComparison.OrdinalIgnoreCase) ||
                pending.Position.X != icon.X ||
                pending.Position.Y != icon.Y)
            {
                continue;
            }

            // 命中该目标位置：移除它及更早的中间目标（Shell 可能按顺序应用多次移动），保留更新的目标
            targets.RemoveRange(0, i + 1);
            if (targets.Count == 0)
            {
                _pendingSelfMoves.Remove(icon.Key);
            }

            return true;
        }

        return false;
    }

    private static Dictionary<string, DesktopIconInfo> CaptureSnapshot(IReadOnlyList<DesktopIconInfo> icons)
    {
        var snapshot = new Dictionary<string, DesktopIconInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in icons)
        {
            // 含系统虚拟图标（回收站 / 此电脑等）：统一以 Key 作为快照标识，才能检测其被用户拖动
            if (!string.IsNullOrWhiteSpace(icon.Key))
            {
                snapshot[icon.Key] = icon;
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
