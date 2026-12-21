using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Desktop.ShellIntegration;

namespace DesktopOrganizer.Desktop.DesktopHost;

/// <summary>
/// 方案 A′ 分组面板宿主：
/// - 使用无 WS_EX_LAYERED 的 HwndSource 子窗口挂载到 SHELLDLL_DefView（位于原生图标上方）；
/// - 通过 SetWindowRgn 把内容区从窗口区域中镂空，只保留不透明标题栏与边框，内容区完全由原生桌面图标视图处理（点击穿透）；
/// - 监听 DefView 句柄变化，Explorer 重启后自动销毁旧句柄并在新 DefView 上重建全部面板。
/// </summary>
public sealed class WpfDesktopGroupPanelHost : IDesktopGroupPanelHost, IDisposable
{
    private const int TitleBarHeightDip = 36;
    private const int BorderThicknessDip = 3;
    private const int CornerRadiusDip = 14;
    private const int WmSetCursor = 0x0020;
    private const int WmContextMenu = 0x007B;
    private const int WmMouseMove = 0x0200;
    private const int WmLeftButtonDown = 0x0201;
    private const int WmLeftButtonUp = 0x0202;
    private const int WmCaptureChanged = 0x0215;
    private const int MenuRename = 1;
    private const int MenuToggleCollapse = 2;
    private const int MenuToggleLock = 3;
    private const int MenuDelete = 4;

    private readonly IMonitorService _monitorService;
    private readonly IAppLogger? _logger;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _shellWatchTimer;
    private readonly Dictionary<string, PanelEntry> _panels = new(StringComparer.Ordinal);
    private IntPtr _defView;
    private bool _lightTheme;
    private bool _globalLayoutLocked;
    private bool _disposed;

    public event EventHandler<DesktopGroupActionRequestedEventArgs>? ActionRequested;

    public event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanged;

    public event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanging;

    public WpfDesktopGroupPanelHost(IMonitorService monitorService, IAppLogger? logger = null)
    {
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _logger = logger;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _defView = DesktopShellSession.FindDefView();

        _shellWatchTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(1000)
        };
        _shellWatchTimer.Tick += OnShellWatchTick;
        _shellWatchTimer.Start();
    }

    /// <summary>M4.6：全局「锁定桌面布局」开关，开启时禁止所有分组面板拖动 / 缩放（等效全部分组锁定）。</summary>
    public void ApplyGlobalLayoutLock(bool locked)
    {
        _globalLayoutLocked = locked;
    }

    /// <summary>M3.4：切换面板边框配色（深色 / 浅色主题）并重建现有面板以立即生效。</summary>
    public void ApplyTheme(bool lightTheme)
    {
        if (_lightTheme == lightTheme)
        {
            return;
        }

        _lightTheme = lightTheme;
        RunOnUiThreadAsync(() =>
        {
            if (_disposed)
            {
                return;
            }

            foreach (var entry in _panels.Values)
            {
                if (entry.Source is not null)
                {
                    RecreatePanel(entry);
                }
            }
        });
    }

    public Task ShowPanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            if (_panels.TryGetValue(panel.GroupId, out var existing))
            {
                existing.Descriptor = panel;
                RecreatePanel(existing);
            }
            else
            {
                var entry = new PanelEntry(panel);
                _panels[panel.GroupId] = entry;
                RecreatePanel(entry);
            }
        });
    }

    public Task UpdatePanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            if (!_panels.TryGetValue(panel.GroupId, out var entry))
            {
                entry = new PanelEntry(panel);
                _panels[panel.GroupId] = entry;
            }
            else
            {
                entry.Descriptor = panel;
            }

            RecreatePanel(entry);
        });
    }

    public Task HidePanelAsync(string groupId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            if (_panels.Remove(groupId, out var entry))
            {
                DisposePanel(entry);
            }
        });
    }

    public Task HideAllPanelsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RunOnUiThreadAsync(() =>
        {
            foreach (var entry in _panels.Values)
            {
                DisposePanel(entry);
            }

            _panels.Clear();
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
        foreach (var entry in _panels.Values)
        {
            DisposePanel(entry);
        }

        _panels.Clear();
    }

    private void OnShellWatchTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var current = DesktopShellSession.FindDefView();
        if (current == _defView)
        {
            return;
        }

        _logger?.Warn($"分组面板宿主检测到 DefView 变化：old=0x{_defView:X} new=0x{current:X}");
        _defView = current;

        foreach (var entry in _panels.Values)
        {
            DisposePanel(entry);
        }

        if (current == IntPtr.Zero)
        {
            return;
        }

        foreach (var entry in _panels.Values)
        {
            RecreatePanel(entry);
        }
    }

    private void RecreatePanel(PanelEntry entry)
    {
        DisposePanel(entry);
        if (_defView == IntPtr.Zero || !DesktopNativeMethods.IsWindow(_defView))
        {
            _defView = DesktopShellSession.FindDefView();
            if (_defView == IntPtr.Zero)
            {
                return;
            }
        }

        try
        {
            CreatePanel(entry);
        }
        catch (Exception ex)
        {
            _logger?.Error($"创建分组面板失败（{entry.Descriptor.Name}）：{ex.Message}", ex);
        }
    }

    private void CreatePanel(PanelEntry entry)
    {
        var descriptor = entry.Descriptor;
        var monitors = _monitorService.GetMonitors();
        var monitor = monitors.FirstOrDefault(item =>
                          string.Equals(item.MonitorId, descriptor.MonitorId, StringComparison.OrdinalIgnoreCase))
                      ?? monitors.FirstOrDefault();
        var dpiScale = monitor?.DpiScale ?? 1.0;
        if (dpiScale <= 0)
        {
            dpiScale = 1.0;
        }

        var monitorOffsetX = monitor?.Bounds.X ?? 0;
        var monitorOffsetY = monitor?.Bounds.Y ?? 0;

        if (!DesktopNativeMethods.GetWindowRect(_defView, out var defViewRect))
        {
            return;
        }

        var width = Math.Max(1, descriptor.Width);
        var fullHeight = Math.Max(1, descriptor.Height);
        var titleHeightPx = (int)Math.Round(TitleBarHeightDip * dpiScale);
        var renderHeight = descriptor.IsCollapsed ? titleHeightPx : fullHeight;
        var x = monitorOffsetX + descriptor.X - defViewRect.Left;
        var y = monitorOffsetY + descriptor.Y - defViewRect.Top;

        var background = ParseColor(descriptor.BackgroundColor, Color.FromRgb(0x1F, 0x2A, 0x37));
        var backgroundBrush = new SolidColorBrush(background);
        backgroundBrush.Freeze();
        var borderBrush = new SolidColorBrush(
            _lightTheme ? Color.FromRgb(0x25, 0x63, 0xEB) : Color.FromRgb(0x4E, 0xA1, 0xFF));
        borderBrush.Freeze();
        var foregroundBrush = new SolidColorBrush(GetContrastingForeground(background));
        foregroundBrush.Freeze();

        var parameters = new HwndSourceParameters($"DesktopOrganizerPanel_{descriptor.GroupId}")
        {
            ParentWindow = _defView,
            PositionX = x,
            PositionY = y,
            Width = width,
            Height = renderHeight,
            WindowStyle = unchecked((int)(DesktopNativeMethods.WS_CHILD |
                                         DesktopNativeMethods.WS_VISIBLE |
                                         DesktopNativeMethods.WS_CLIPSIBLINGS)),
            ExtendedWindowStyle = 0,
            UsesPerPixelOpacity = false
        };

        var source = new HwndSource(parameters);
        var hwnd = source.Handle;
        source.AddHook((IntPtr hookHwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            OnPanelMessage(entry, hookHwnd, msg, wParam, lParam, ref handled);
            return IntPtr.Zero;
        });

        var root = new Grid { Background = backgroundBrush };
        var titleBar = new Border
        {
            Height = TitleBarHeightDip,
            VerticalAlignment = VerticalAlignment.Top,
            Background = backgroundBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        titleBar.Child = new TextBlock
        {
            Text = descriptor.Name,
            Foreground = foregroundBrush,
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        root.Children.Add(titleBar);

        if (!descriptor.IsCollapsed)
        {
            root.Children.Add(new Border
            {
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(BorderThicknessDip),
                IsHitTestVisible = false
            });
        }

        source.RootVisual = root;

        DesktopNativeMethods.SetWindowPos(
            hwnd,
            DesktopNativeMethods.HWND_TOP,
            x,
            y,
            width,
            renderHeight,
            DesktopNativeMethods.SWP_NOACTIVATE |
            DesktopNativeMethods.SWP_SHOWWINDOW |
            DesktopNativeMethods.SWP_FRAMECHANGED);

        ApplyRegion(hwnd, width, renderHeight, dpiScale, descriptor.IsCollapsed);

        entry.Source = source;
        entry.Hwnd = hwnd;
        entry.WindowX = x;
        entry.WindowY = y;
        entry.WindowWidth = width;
        entry.WindowHeight = renderHeight;
        entry.DpiScale = dpiScale;
        entry.Drag = null;
    }

    private void OnPanelMessage(PanelEntry entry, IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WmContextMenu:
                handled = true;
                ShowTitleBarMenu(entry, hwnd);
                break;

            case WmSetCursor:
                handled = TrySetHoverCursor(entry, hwnd);
                break;

            case WmLeftButtonDown:
                if (BeginDrag(entry, hwnd, lParam))
                {
                    handled = true;
                }

                break;

            case WmMouseMove:
                if (entry.Drag is not null)
                {
                    UpdateDrag(entry, hwnd);
                    handled = true;
                }

                break;

            case WmLeftButtonUp:
                if (entry.Drag is not null)
                {
                    EndDrag(entry);
                    handled = true;
                }

                break;

            case WmCaptureChanged:
                if (entry.Drag is not null && wParam != hwnd)
                {
                    EndDrag(entry);
                }

                break;
        }
    }

    private DragMode? HitTestDragMode(PanelEntry entry, int clientX, int clientY)
    {
        if (entry.Descriptor.IsLocked || _globalLayoutLocked)
        {
            return null;
        }

        if (entry.Descriptor.IsCollapsed)
        {
            return DragMode.Move;
        }

        var scale = entry.DpiScale > 0 ? entry.DpiScale : 1.0;
        var titlePx = (int)Math.Round(TitleBarHeightDip * scale);
        var borderPx = Math.Max(2, (int)Math.Round(BorderThicknessDip * scale));
        var width = entry.WindowWidth;
        var height = entry.WindowHeight;

        if (clientY < titlePx)
        {
            return DragMode.Move;
        }

        bool left = clientX <= borderPx;
        bool right = clientX >= width - borderPx;
        bool bottom = clientY >= height - borderPx;
        if (bottom && left)
        {
            return DragMode.ResizeLeftBottom;
        }

        if (bottom && right)
        {
            return DragMode.ResizeRightBottom;
        }

        if (bottom)
        {
            return DragMode.ResizeBottom;
        }

        if (left)
        {
            return DragMode.ResizeLeft;
        }

        return right ? DragMode.ResizeRight : null;
    }

    private bool BeginDrag(PanelEntry entry, IntPtr hwnd, IntPtr lParam)
    {
        var value = lParam.ToInt64();
        int clientX = unchecked((short)(value & 0xFFFF));
        int clientY = unchecked((short)((value >> 16) & 0xFFFF));
        var mode = HitTestDragMode(entry, clientX, clientY);
        if (mode is null || !DesktopNativeMethods.GetCursorPos(out var cursor))
        {
            return false;
        }

        entry.Drag = new DragState
        {
            Mode = mode.Value,
            StartCursorX = cursor.X,
            StartCursorY = cursor.Y,
            StartX = entry.WindowX,
            StartY = entry.WindowY,
            StartWidth = entry.WindowWidth,
            StartHeight = entry.WindowHeight,
            DpiScale = entry.DpiScale
        };
        DesktopNativeMethods.SetCapture(hwnd);
        return true;
    }

    private void UpdateDrag(PanelEntry entry, IntPtr hwnd)
    {
        var drag = entry.Drag;
        if (drag is null || !DesktopNativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        int dx = cursor.X - drag.StartCursorX;
        int dy = cursor.Y - drag.StartCursorY;
        int x = drag.StartX;
        int y = drag.StartY;
        int width = drag.StartWidth;
        int height = drag.StartHeight;
        var scale = drag.DpiScale > 0 ? drag.DpiScale : 1.0;
        int minWidth = (int)Math.Round((GroupGridMetrics.IconCellWidth + 2 * GroupGridMetrics.ContentPadding) * scale);
        int minHeight = (int)Math.Round((GroupGridMetrics.TitleBarHeight + GroupGridMetrics.IconCellHeight + 2 * GroupGridMetrics.ContentPadding) * scale);

        switch (drag.Mode)
        {
            case DragMode.Move:
                x = drag.StartX + dx;
                y = drag.StartY + dy;
                break;

            case DragMode.ResizeRight:
                width = Math.Max(minWidth, drag.StartWidth + dx);
                break;

            case DragMode.ResizeBottom:
                height = Math.Max(minHeight, drag.StartHeight + dy);
                break;

            case DragMode.ResizeRightBottom:
                width = Math.Max(minWidth, drag.StartWidth + dx);
                height = Math.Max(minHeight, drag.StartHeight + dy);
                break;

            case DragMode.ResizeLeft:
                width = Math.Max(minWidth, drag.StartWidth - dx);
                x = drag.StartX + (drag.StartWidth - width);
                break;

            case DragMode.ResizeLeftBottom:
                width = Math.Max(minWidth, drag.StartWidth - dx);
                x = drag.StartX + (drag.StartWidth - width);
                height = Math.Max(minHeight, drag.StartHeight + dy);
                break;
        }

        if (x == entry.WindowX && y == entry.WindowY && width == entry.WindowWidth && height == entry.WindowHeight)
        {
            return;
        }

        entry.WindowX = x;
        entry.WindowY = y;
        entry.WindowWidth = width;
        entry.WindowHeight = height;
        DesktopNativeMethods.SetWindowPos(
            hwnd,
            IntPtr.Zero,
            x,
            y,
            width,
            height,
            DesktopNativeMethods.SWP_NOZORDER |
            DesktopNativeMethods.SWP_NOACTIVATE |
            DesktopNativeMethods.SWP_SHOWWINDOW);

        if (!entry.Descriptor.IsCollapsed)
        {
            ApplyRegion(hwnd, width, height, scale, collapsed: false);
        }

        // 实时预览：节流触发（约 30ms / 次），让组内图标在拖动 / 缩放过程中跟随面板移动
        var now = DateTime.UtcNow;
        if ((now - drag.LastLiveBoundsUtc).TotalMilliseconds >= 30 &&
            TryComputeRelativeBounds(entry, out var liveMonitorId, out var liveBounds))
        {
            drag.LastLiveBoundsUtc = now;
            BoundsChanging?.Invoke(
                this,
                new DesktopGroupBoundsChangedEventArgs(entry.Descriptor.GroupId, liveMonitorId, liveBounds));
        }
    }

    /// <summary>按面板窗口当前屏幕位置计算所属显示器与相对该显示器的最终边界（含工作区钳制）。</summary>
    private bool TryComputeRelativeBounds(PanelEntry entry, out string monitorId, out PixelRect bounds)
    {
        monitorId = string.Empty;
        bounds = default;
        if (_defView == IntPtr.Zero || !DesktopNativeMethods.GetWindowRect(_defView, out var defViewRect))
        {
            return false;
        }

        var monitors = _monitorService.GetMonitors();
        if (monitors.Count == 0)
        {
            return false;
        }

        var descriptor = entry.Descriptor;
        int virtualLeft = defViewRect.Left + entry.WindowX;
        int virtualTop = defViewRect.Top + entry.WindowY;
        var center = new PixelPoint(virtualLeft + entry.WindowWidth / 2, virtualTop + entry.WindowHeight / 2);
        var monitor = DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, center) ?? monitors[0];

        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workRight = workLeft + monitor.WorkArea.Width;
        var workBottom = workTop + monitor.WorkArea.Height;

        int width = descriptor.IsCollapsed ? descriptor.Width : entry.WindowWidth;
        int height = descriptor.IsCollapsed ? descriptor.Height : entry.WindowHeight;
        int relativeLeft = virtualLeft - monitor.Bounds.X;
        int relativeTop = virtualTop - monitor.Bounds.Y;
        int maxLeft = Math.Max(workLeft, workRight - entry.WindowWidth);
        int maxTop = Math.Max(workTop, workBottom - entry.WindowHeight);
        int clampedLeft = Math.Clamp(relativeLeft, workLeft, maxLeft);
        int clampedTop = Math.Clamp(relativeTop, workTop, maxTop);

        monitorId = monitor.MonitorId;
        bounds = new PixelRect(clampedLeft, clampedTop, width, height);
        return true;
    }

    private void EndDrag(PanelEntry entry)
    {
        var drag = entry.Drag;
        if (drag is null)
        {
            return;
        }

        entry.Drag = null;
        DesktopNativeMethods.ReleaseCapture();

        bool changed = entry.WindowX != drag.StartX ||
                       entry.WindowY != drag.StartY ||
                       entry.WindowWidth != drag.StartWidth ||
                       entry.WindowHeight != drag.StartHeight;
        if (!changed)
        {
            return;
        }

        if (!TryComputeRelativeBounds(entry, out var monitorId, out var bounds))
        {
            return;
        }

        var groupId = entry.Descriptor.GroupId;
        _dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            if (!_disposed)
            {
                BoundsChanged?.Invoke(this, new DesktopGroupBoundsChangedEventArgs(groupId, monitorId, bounds));
            }
        }));
    }

    private bool TrySetHoverCursor(PanelEntry entry, IntPtr hwnd)
    {
        if (entry.Drag is not null)
        {
            return true;
        }

        if (entry.Descriptor.IsLocked)
        {
            return false;
        }

        if (!DesktopNativeMethods.GetCursorPos(out var cursor) ||
            !DesktopNativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return false;
        }

        var mode = HitTestDragMode(entry, cursor.X - rect.Left, cursor.Y - rect.Top);
        if (mode is null)
        {
            return false;
        }

        IntPtr cursorId = mode switch
        {
            DragMode.Move => DesktopNativeMethods.IDC_SIZEALL,
            DragMode.ResizeRight or DragMode.ResizeLeft => DesktopNativeMethods.IDC_SIZEWE,
            DragMode.ResizeBottom => DesktopNativeMethods.IDC_SIZENS,
            DragMode.ResizeRightBottom or DragMode.ResizeLeftBottom => DesktopNativeMethods.IDC_SIZENWSE,
            _ => DesktopNativeMethods.IDC_ARROW
        };
        DesktopNativeMethods.SetCursor(DesktopNativeMethods.LoadCursorW(IntPtr.Zero, cursorId));
        return true;
    }

    private void ShowTitleBarMenu(PanelEntry entry, IntPtr hwnd)
    {
        var descriptor = entry.Descriptor;
        var menu = DesktopNativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            // 全局「锁定桌面布局」时禁止通过标题栏菜单执行布局变更（重命名 / 折叠展开 / 删除分组），仅保留锁定开关
            var layoutFlags = _globalLayoutLocked
                ? DesktopNativeMethods.MF_STRING | DesktopNativeMethods.MF_GRAYED | DesktopNativeMethods.MF_DISABLED
                : DesktopNativeMethods.MF_STRING;
            DesktopNativeMethods.AppendMenuW(menu, layoutFlags, new IntPtr(MenuRename), "重命名");
            DesktopNativeMethods.AppendMenuW(
                menu,
                layoutFlags,
                new IntPtr(MenuToggleCollapse),
                descriptor.IsCollapsed ? "展开" : "折叠");
            DesktopNativeMethods.AppendMenuW(
                menu,
                DesktopNativeMethods.MF_STRING,
                new IntPtr(MenuToggleLock),
                descriptor.IsLocked ? "解锁" : "锁定");
            DesktopNativeMethods.AppendMenuW(menu, DesktopNativeMethods.MF_SEPARATOR, IntPtr.Zero, null);
            DesktopNativeMethods.AppendMenuW(menu, layoutFlags, new IntPtr(MenuDelete), "删除分组");

            if (!DesktopNativeMethods.GetCursorPos(out var cursor))
            {
                return;
            }

            int command = DesktopNativeMethods.TrackPopupMenuEx(
                menu,
                DesktopNativeMethods.TPM_LEFTALIGN | DesktopNativeMethods.TPM_RIGHTBUTTON | DesktopNativeMethods.TPM_RETURNCMD,
                cursor.X,
                cursor.Y,
                hwnd,
                IntPtr.Zero);
            DesktopGroupPanelAction? action = command switch
            {
                MenuRename => DesktopGroupPanelAction.Rename,
                MenuToggleCollapse => DesktopGroupPanelAction.ToggleCollapse,
                MenuToggleLock => DesktopGroupPanelAction.ToggleLock,
                MenuDelete => DesktopGroupPanelAction.Delete,
                _ => null
            };
            if (action is not null &&
                _globalLayoutLocked &&
                action.Value != DesktopGroupPanelAction.ToggleLock)
            {
                // 防御性校验：即使菜单项被绕过触发，全局锁定期间也忽略布局变更动作
                action = null;
            }

            if (action is not null)
            {
                // 延迟到弹出菜单返回后再通知上层（避免在窗口过程内销毁 / 重建面板）
                var actionValue = action.Value;
                var groupId = descriptor.GroupId;
                _dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    if (!_disposed)
                    {
                        ActionRequested?.Invoke(this, new DesktopGroupActionRequestedEventArgs(groupId, actionValue));
                    }
                }));
            }
        }
        finally
        {
            DesktopNativeMethods.DestroyMenu(menu);
        }
    }

    private static void ApplyRegion(IntPtr hwnd, int width, int height, double dpiScale, bool collapsed)
    {
        var radius = (int)Math.Round(CornerRadiusDip * dpiScale);
        var outer = DesktopNativeMethods.CreateRoundRectRgn(0, 0, width + 1, height + 1, radius, radius);
        if (outer == IntPtr.Zero)
        {
            return;
        }

        if (collapsed)
        {
            DesktopNativeMethods.SetWindowRgn(hwnd, outer, true);
            return;
        }

        var titlePx = (int)Math.Round(TitleBarHeightDip * dpiScale);
        var borderPx = (int)Math.Round(BorderThicknessDip * dpiScale);
        var inner = DesktopNativeMethods.CreateRectRgn(borderPx, titlePx, width - borderPx, height - borderPx);
        if (inner != IntPtr.Zero)
        {
            DesktopNativeMethods.CombineRgn(outer, outer, inner, DesktopNativeMethods.RGN_DIFF);
            DesktopNativeMethods.DeleteObject(inner);
        }

        DesktopNativeMethods.SetWindowRgn(hwnd, outer, true);
    }

    private void DisposePanel(PanelEntry entry)
    {
        if (entry.Source is not null)
        {
            try
            {
                entry.Source.Dispose();
            }
            catch (Exception ex)
            {
                _logger?.Debug($"释放分组面板失败：{ex.Message}");
            }

            entry.Source = null;
            entry.Hwnd = IntPtr.Zero;
        }
    }

    private static Color ParseColor(string? text, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return fallback;
        }

        var value = text.Trim();
        if (value.StartsWith('#'))
        {
            value = value[1..];
        }

        if (value.Length == 6 &&
            byte.TryParse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return Color.FromRgb(r, g, b);
        }

        return fallback;
    }

    private static Color GetContrastingForeground(Color background)
    {
        var luminance = 0.299 * background.R + 0.587 * background.G + 0.114 * background.B;
        return luminance > 160 ? Color.FromRgb(0x14, 0x1B, 0x24) : Color.FromRgb(0xF2, 0xF6, 0xFB);
    }

    private Task RunOnUiThreadAsync(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return _dispatcher.InvokeAsync(action).Task;
    }

    private enum DragMode
    {
        Move,
        ResizeRight,
        ResizeBottom,
        ResizeRightBottom,
        ResizeLeft,
        ResizeLeftBottom
    }

    private sealed class DragState
    {
        public DragMode Mode { get; init; }

        public int StartCursorX { get; init; }

        public int StartCursorY { get; init; }

        public int StartX { get; init; }

        public int StartY { get; init; }

        public int StartWidth { get; init; }

        public int StartHeight { get; init; }

        public double DpiScale { get; init; }

        public DateTime LastLiveBoundsUtc { get; set; } = DateTime.MinValue;
    }

    private sealed class PanelEntry
    {
        public PanelEntry(DesktopGroupPanel descriptor)
        {
            Descriptor = descriptor;
        }

        public DesktopGroupPanel Descriptor { get; set; }

        public HwndSource? Source { get; set; }

        public IntPtr Hwnd { get; set; }

        public int WindowX { get; set; }

        public int WindowY { get; set; }

        public int WindowWidth { get; set; }

        public int WindowHeight { get; set; }

        public double DpiScale { get; set; } = 1.0;

        public DragState? Drag { get; set; }
    }
}
