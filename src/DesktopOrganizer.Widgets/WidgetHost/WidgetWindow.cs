using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopOrganizer.Widgets.Hosting;

/// <summary>
/// 小组件宿主窗口（M4.1）：无边框、透明背景、不显示在任务栏 / Alt+Tab、不抢占焦点，
/// 通过 WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE 与 z 序底部保持（位于桌面之上、普通窗口之下）。
/// 支持按住空白 / 文本区域拖动，按住边缘缩放（由 IsLocked 控制）。
/// </summary>
public sealed class WidgetWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80;
    private const long WsExNoActivate = 0x08000000;
    private const int WmWindowPosChanging = 0x0046;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;
    private static readonly IntPtr HwndBottom = new(1);
    private const double ResizeEdgeDip = 8;
    private const double MinWidthDip = 120;
    private const double MinHeightDip = 80;

    private readonly Border _card;

    private bool _isLocked;
    private bool _isPointerDragging;
    private ResizeEdge _resizeEdge = ResizeEdge.None;
    private long _startCursorX;
    private long _startCursorY;
    private double _startLeft;
    private double _startTop;
    private double _startWidth;
    private double _startHeight;
    private double _dpiScale = 1.0;

    public event EventHandler? UserBoundsChanged;

    public WidgetWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = false;
        Focusable = false;
        IsTabStop = false;

        _card = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(90, 0x14, 0x1A, 0x23)),
            Padding = new Thickness(12),
            ClipToBounds = true
        };
        Content = _card;

        SourceInitialized += OnSourceInitialized;
        MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
        MouseMove += OnWindowMouseMove;
        MouseLeftButtonUp += OnWindowMouseLeftButtonUp;
        LostMouseCapture += OnWindowLostMouseCapture;
    }

    public bool IsLocked
    {
        get => _isLocked;
        set
        {
            _isLocked = value;
            if (value)
            {
                Cursor = Cursors.Arrow;
            }
        }
    }

    public void SetContent(FrameworkElement content)
    {
        _card.Child = content;
    }

    public void SetBackgroundOpacity(double opacity)
    {
        opacity = Math.Clamp(opacity, 0.0, 1.0);
        _card.Background = new SolidColorBrush(
            Color.FromArgb((byte)Math.Round(opacity * 255), 0x14, 0x1A, 0x23));
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        long exStyle = NativeMethods.GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
        exStyle |= WsExToolWindow | WsExNoActivate;
        NativeMethods.SetWindowLongPtrW(hwnd, GwlExStyle, new IntPtr(exStyle));

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WindowProc);

        // 初始置于 z 序底部：位于桌面之上、普通应用窗口之下
        NativeMethods.SetWindowPos(
            hwnd,
            HwndBottom,
            0,
            0,
            0,
            0,
            SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmWindowPosChanging)
        {
            var position = Marshal.PtrToStructure<WindowPos>(lParam);
            if ((position.Flags & SwpNoZOrder) == 0 && position.HwndInsertAfter != IntPtr.Zero)
            {
                // 不置顶：始终保持普通窗口 / 桌面图标层上方、普通应用窗口下方
                position.HwndInsertAfter = HwndBottom;
                Marshal.StructureToPtr(position, lParam, false);
            }
        }

        return IntPtr.Zero;
    }

    private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isLocked)
        {
            return;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        var position = e.GetPosition(this);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _dpiScale = dpi > 0 ? dpi : 1.0;
        _resizeEdge = HitTestResizeEdge(position);
        _startCursorX = cursor.X;
        _startCursorY = cursor.Y;
        _startLeft = Left;
        _startTop = Top;
        _startWidth = ActualWidth;
        _startHeight = ActualHeight;
        _isPointerDragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnWindowMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPointerDragging)
        {
            UpdateHoverCursor(e.GetPosition(this));
            return;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        var dx = (cursor.X - _startCursorX) / _dpiScale;
        var dy = (cursor.Y - _startCursorY) / _dpiScale;
        if (_resizeEdge == ResizeEdge.None)
        {
            Left = _startLeft + dx;
            Top = _startTop + dy;
            return;
        }

        double left = _startLeft;
        double top = _startTop;
        double width = _startWidth;
        double height = _startHeight;

        if (_resizeEdge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
        {
            var newLeft = Math.Min(_startLeft + dx, _startLeft + _startWidth - MinWidthDip);
            width = _startWidth - (newLeft - _startLeft);
            left = newLeft;
        }

        if (_resizeEdge is ResizeEdge.Right or ResizeEdge.TopRight or ResizeEdge.BottomRight)
        {
            width = Math.Max(MinWidthDip, _startWidth + dx);
        }

        if (_resizeEdge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight)
        {
            var newTop = Math.Min(_startTop + dy, _startTop + _startHeight - MinHeightDip);
            height = _startHeight - (newTop - _startTop);
            top = newTop;
        }

        if (_resizeEdge is ResizeEdge.Bottom or ResizeEdge.BottomLeft or ResizeEdge.BottomRight)
        {
            height = Math.Max(MinHeightDip, _startHeight + dy);
        }

        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    private void OnWindowMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDragging)
        {
            return;
        }

        _isPointerDragging = false;
        _resizeEdge = ResizeEdge.None;
        ReleaseMouseCapture();
        UserBoundsChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void OnWindowLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_isPointerDragging)
        {
            return;
        }

        _isPointerDragging = false;
        _resizeEdge = ResizeEdge.None;
        UserBoundsChanged?.Invoke(this, EventArgs.Empty);
    }

    private ResizeEdge HitTestResizeEdge(Point position)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        bool left = position.X <= ResizeEdgeDip;
        bool right = position.X >= width - ResizeEdgeDip;
        bool top = position.Y <= ResizeEdgeDip;
        bool bottom = position.Y >= height - ResizeEdgeDip;
        if (left && top)
        {
            return ResizeEdge.TopLeft;
        }

        if (right && top)
        {
            return ResizeEdge.TopRight;
        }

        if (left && bottom)
        {
            return ResizeEdge.BottomLeft;
        }

        if (right && bottom)
        {
            return ResizeEdge.BottomRight;
        }

        if (left)
        {
            return ResizeEdge.Left;
        }

        if (right)
        {
            return ResizeEdge.Right;
        }

        if (top)
        {
            return ResizeEdge.Top;
        }

        return bottom ? ResizeEdge.Bottom : ResizeEdge.None;
    }

    private void UpdateHoverCursor(Point position)
    {
        if (_isLocked)
        {
            Cursor = Cursors.Arrow;
            return;
        }

        var edge = HitTestResizeEdge(position);
        Cursor = edge switch
        {
            ResizeEdge.Left or ResizeEdge.Right => Cursors.SizeWE,
            ResizeEdge.Top or ResizeEdge.Bottom => Cursors.SizeNS,
            ResizeEdge.TopLeft or ResizeEdge.BottomRight => Cursors.SizeNWSE,
            ResizeEdge.TopRight or ResizeEdge.BottomLeft => Cursors.SizeNESW,
            _ => Cursors.SizeAll
        };
    }

    private enum ResizeEdge
    {
        None,
        Left,
        Right,
        Top,
        Bottom,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Hwnd;
        public IntPtr HwndInsertAfter;
        public int X;
        public int Y;
        public int Cx;
        public int Cy;
        public uint Flags;
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);
    }
}
