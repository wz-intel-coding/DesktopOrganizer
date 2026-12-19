using System.Runtime.InteropServices;
using DesktopOrganizer.Core.Interfaces;

namespace DesktopOrganizer.Infrastructure.Windows;

/// <summary>
/// 基于 Win32 Shell_NotifyIcon 的系统托盘服务。
/// 右键菜单项与原方案保持一致；仅在「退出软件」时由上层真正退出进程。
/// </summary>
public sealed class ShellTrayService : ITrayService
{
    private const uint IconId = 1;
    private const uint MenuOpenCenter = 1001;
    private const uint MenuShowAllWidgets = 1002;
    private const uint MenuHideAllWidgets = 1003;
    private const uint MenuToggleLayoutLock = 1004;
    private const uint MenuSettings = 1005;
    private const uint MenuCheckUpdate = 1006;
    private const uint MenuExit = 1007;

    private readonly IAppLogger? _logger;
    private readonly TrayNativeMethods.WndProcDelegate _wndProc;

    private IntPtr _hwnd;
    private IntPtr _iconHandle;
    private IntPtr _hInstance;
    private uint _taskbarCreatedMessage;
    private string? _registeredClassName;
    private bool _iconAdded;
    private bool _layoutLocked;
    private bool _initialized;
    private bool _disposed;

    public event EventHandler? OpenCenterRequested;

    public event EventHandler? ShowAllWidgetsRequested;

    public event EventHandler? HideAllWidgetsRequested;

    public event EventHandler? ToggleLayoutLockedRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler? CheckUpdateRequested;

    public event EventHandler? ExitRequested;

    public ShellTrayService(IAppLogger? logger = null)
    {
        _logger = logger;
        _wndProc = WndProc;
    }

    public void Initialize()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized)
        {
            return;
        }

        _hInstance = TrayNativeMethods.GetModuleHandleW(null);
        var className = "DesktopOrganizer.TrayWindow." + Guid.NewGuid().ToString("N");
        var windowClass = new TrayNativeMethods.WndClassEx
        {
            CbSize = (uint)Marshal.SizeOf<TrayNativeMethods.WndClassEx>(),
            Style = 0,
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            HInstance = _hInstance,
            LpszClassName = className
        };

        var atom = TrayNativeMethods.RegisterClassExW(ref windowClass);
        if (atom == 0)
        {
            var error = Marshal.GetLastWin32Error();
            _logger?.Error($"注册托盘窗口类失败，Win32 错误码：{error}");
            throw new InvalidOperationException($"注册托盘窗口类失败（Win32 错误码 {error}）。");
        }

        _registeredClassName = className;
        _hwnd = TrayNativeMethods.CreateWindowExW(
            0,
            className,
            "DesktopOrganizer.TrayWindow",
            0,
            0,
            0,
            0,
            0,
            IntPtr.Zero,
            IntPtr.Zero,
            _hInstance,
            IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            var error = Marshal.GetLastWin32Error();
            CleanupWindowResources();
            _logger?.Error($"创建托盘消息窗口失败，Win32 错误码：{error}");
            throw new InvalidOperationException($"创建托盘消息窗口失败（Win32 错误码 {error}）。");
        }

        _iconHandle = TrayNativeMethods.LoadIconW(IntPtr.Zero, TrayNativeMethods.IdiApplication);
        _taskbarCreatedMessage = TrayNativeMethods.RegisterWindowMessageW("TaskbarCreated");
        AddTrayIcon(throwOnFailure: true);
        _initialized = true;
        _logger?.Info("系统托盘图标已注册");
    }

    public void SetLayoutLocked(bool locked)
    {
        _layoutLocked = locked;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (_hwnd != IntPtr.Zero && _iconAdded)
            {
                var data = CreateNotifyIconData();
                TrayNativeMethods.Shell_NotifyIconW(TrayNativeMethods.NimDelete, ref data);
                _iconAdded = false;
            }

            CleanupWindowResources();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放系统托盘资源失败", ex);
        }
    }

    private void AddTrayIcon(bool throwOnFailure)
    {
        var data = CreateNotifyIconData();
        if (TrayNativeMethods.Shell_NotifyIconW(TrayNativeMethods.NimAdd, ref data))
        {
            _iconAdded = true;
            return;
        }

        var error = Marshal.GetLastWin32Error();
        _logger?.Error($"添加系统托盘图标失败，Win32 错误码：{error}");
        if (throwOnFailure)
        {
            throw new InvalidOperationException($"添加系统托盘图标失败（Win32 错误码 {error}）。");
        }
    }

    private TrayNativeMethods.NotifyIconData CreateNotifyIconData() =>
        new()
        {
            CbSize = Marshal.SizeOf<TrayNativeMethods.NotifyIconData>(),
            HWnd = _hwnd,
            UId = IconId,
            UFlags = TrayNativeMethods.NifMessage | TrayNativeMethods.NifIcon | TrayNativeMethods.NifTip,
            UCallbackMessage = TrayNativeMethods.CallbackMessage,
            HIcon = _iconHandle,
            SzTip = "Desktop Organizer",
            SzInfo = string.Empty,
            SzInfoTitle = string.Empty
        };

    private void CleanupWindowResources()
    {
        if (_hwnd != IntPtr.Zero)
        {
            TrayNativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        if (_registeredClassName is not null && _hInstance != IntPtr.Zero)
        {
            TrayNativeMethods.UnregisterClassW(_registeredClassName, _hInstance);
            _registeredClassName = null;
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == TrayNativeMethods.CallbackMessage)
        {
            var mouseMessage = (uint)(lParam.ToInt64() & 0xFFFF);
            if (mouseMessage == TrayNativeMethods.WmLButtonUp)
            {
                OpenCenterRequested?.Invoke(this, EventArgs.Empty);
                return IntPtr.Zero;
            }

            if (mouseMessage == TrayNativeMethods.WmRButtonUp || mouseMessage == TrayNativeMethods.WmContextMenu)
            {
                ShowContextMenu();
                return IntPtr.Zero;
            }

            return IntPtr.Zero;
        }

        if (_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage)
        {
            _iconAdded = false;
            try
            {
                AddTrayIcon(throwOnFailure: false);
            }
            catch (Exception ex)
            {
                _logger?.Error("任务栏重建后恢复托盘图标失败", ex);
            }

            return IntPtr.Zero;
        }

        return TrayNativeMethods.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var menu = TrayNativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            AppendMenuItem(menu, TrayNativeMethods.MfString, MenuOpenCenter, "打开管理中心");
            AppendMenuItem(menu, TrayNativeMethods.MfString, MenuShowAllWidgets, "显示全部桌面组件");
            AppendMenuItem(menu, TrayNativeMethods.MfString, MenuHideAllWidgets, "隐藏全部桌面组件");
            AppendMenuItem(
                menu,
                TrayNativeMethods.MfString | (_layoutLocked ? TrayNativeMethods.MfChecked : 0),
                MenuToggleLayoutLock,
                "锁定桌面布局");
            TrayNativeMethods.AppendMenuW(menu, TrayNativeMethods.MfSeparator, UIntPtr.Zero, null);
            AppendMenuItem(menu, TrayNativeMethods.MfString, MenuSettings, "设置");
            AppendMenuItem(menu, TrayNativeMethods.MfString, MenuCheckUpdate, "检查更新");
            AppendMenuItem(menu, TrayNativeMethods.MfString, MenuExit, "退出软件");

            TrayNativeMethods.SetForegroundWindow(_hwnd);
            TrayNativeMethods.GetCursorPos(out var cursor);
            var command = TrayNativeMethods.TrackPopupMenuEx(
                menu,
                TrayNativeMethods.TpmLeftAlign |
                TrayNativeMethods.TpmRightButton |
                TrayNativeMethods.TpmNonNotify |
                TrayNativeMethods.TpmReturnCmd,
                cursor.X,
                cursor.Y,
                _hwnd,
                IntPtr.Zero);
            TrayNativeMethods.PostMessageW(_hwnd, TrayNativeMethods.WmNull, IntPtr.Zero, IntPtr.Zero);
            RaiseMenuCommand(command);
        }
        finally
        {
            TrayNativeMethods.DestroyMenu(menu);
        }
    }

    private static void AppendMenuItem(IntPtr menu, uint flags, uint id, string text)
    {
        TrayNativeMethods.AppendMenuW(menu, flags, new UIntPtr(id), text);
    }

    private void RaiseMenuCommand(uint command)
    {
        switch (command)
        {
            case MenuOpenCenter:
                OpenCenterRequested?.Invoke(this, EventArgs.Empty);
                break;
            case MenuShowAllWidgets:
                ShowAllWidgetsRequested?.Invoke(this, EventArgs.Empty);
                break;
            case MenuHideAllWidgets:
                HideAllWidgetsRequested?.Invoke(this, EventArgs.Empty);
                break;
            case MenuToggleLayoutLock:
                ToggleLayoutLockedRequested?.Invoke(this, EventArgs.Empty);
                break;
            case MenuSettings:
                SettingsRequested?.Invoke(this, EventArgs.Empty);
                break;
            case MenuCheckUpdate:
                CheckUpdateRequested?.Invoke(this, EventArgs.Empty);
                break;
            case MenuExit:
                ExitRequested?.Invoke(this, EventArgs.Empty);
                break;
            default:
                break;
        }
    }
}
