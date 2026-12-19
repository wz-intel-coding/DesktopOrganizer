using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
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
    private const int WmContextMenu = 0x007B;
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
    private bool _disposed;

    public event EventHandler<DesktopGroupActionRequestedEventArgs>? ActionRequested;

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
        var borderBrush = new SolidColorBrush(Color.FromRgb(0x4E, 0xA1, 0xFF));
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
            if (msg == WmContextMenu)
            {
                handled = true;
                ShowTitleBarMenu(entry, hookHwnd);
            }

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
            DesktopNativeMethods.AppendMenuW(menu, DesktopNativeMethods.MF_STRING, new IntPtr(MenuRename), "重命名");
            DesktopNativeMethods.AppendMenuW(
                menu,
                DesktopNativeMethods.MF_STRING,
                new IntPtr(MenuToggleCollapse),
                descriptor.IsCollapsed ? "展开" : "折叠");
            DesktopNativeMethods.AppendMenuW(
                menu,
                DesktopNativeMethods.MF_STRING,
                new IntPtr(MenuToggleLock),
                descriptor.IsLocked ? "解锁" : "锁定");
            DesktopNativeMethods.AppendMenuW(menu, DesktopNativeMethods.MF_SEPARATOR, IntPtr.Zero, null);
            DesktopNativeMethods.AppendMenuW(menu, DesktopNativeMethods.MF_STRING, new IntPtr(MenuDelete), "删除分组");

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
            if (action is not null)
            {
                ActionRequested?.Invoke(this, new DesktopGroupActionRequestedEventArgs(descriptor.GroupId, action.Value));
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

    private sealed class PanelEntry
    {
        public PanelEntry(DesktopGroupPanel descriptor)
        {
            Descriptor = descriptor;
        }

        public DesktopGroupPanel Descriptor { get; set; }

        public HwndSource? Source { get; set; }

        public IntPtr Hwnd { get; set; }
    }
}
