using System.Runtime.InteropServices;

namespace DesktopOrganizer.Desktop.ShellIntegration;

/// <summary>Shell COM 接口定义（与 Windows SDK ShObjIdl_core.h / ExDisp.idl 的 vtable 顺序保持一致）。</summary>
internal static class ShellGuids
{
    public static readonly Guid CLSID_ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    public static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    public static readonly Guid IID_IFolderView2 = new("1AF3A467-214F-4298-908E-06B03E0B39F9");
    public static readonly Guid IID_IShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
}

internal static class ShellConstants
{
    public const int SWC_DESKTOP = 8;
    public const int SWFO_NEEDDISPATCH = 1;

    public const uint SVGIO_ALLVIEW = 0x2;

    public const int SIGDN_NORMALDISPLAY = 0x00000000;
    public const int SIGDN_FILESYSPATH = unchecked((int)0x80058000);

    public const uint SFGAO_FOLDER = 0x20000000;

    public const uint SVSI_SELECT = 0x1;
    public const uint SVSI_POSITIONITEM = 0x80;
    public const uint SVSI_NOTAKEFOCUS = 0x40000000;

    public const uint FWF_AUTOARRANGE = 0x1;
    public const uint FWF_DESKTOP = 0x20;
    public const uint FWF_TRANSPARENT = 0x100;
    public const uint FWF_NOICONS = 0x1000;
}

[StructLayout(LayoutKind.Sequential)]
internal struct POINT
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}

[ComImport]
[Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IOleServiceProvider
{
    [PreserveSig]
    int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppvObject);
}

/// <summary>IShellWindows（dual，继承 IDispatch；vtable 顺序按 ExDisp.idl）。</summary>
[ComImport]
[Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellWindows
{
    // IDispatch
    [PreserveSig]
    int GetTypeInfoCount(out uint pctinfo);

    [PreserveSig]
    int GetTypeInfo(uint iTInfo, uint lcid, out IntPtr ppTInfo);

    [PreserveSig]
    int GetIDsOfNames(ref Guid riid, IntPtr rgszNames, uint cNames, uint lcid, out int rgDispId);

    [PreserveSig]
    int Invoke(int dispIdMember, ref Guid riid, uint lcid, ushort wFlags, IntPtr pDispParams, out IntPtr pVarResult, IntPtr pExcepInfo, out uint puArgErr);

    // IShellWindows
    [PreserveSig]
    int get_Count(out int count);

    [PreserveSig]
    int Item([MarshalAs(UnmanagedType.Struct)] ref object index, out object? folder);

    [PreserveSig]
    int _NewEnum(out IntPtr ppunk);

    [PreserveSig]
    int Register(IntPtr pid, int hwnd, int swClass, out int plCookie);

    [PreserveSig]
    int RegisterPending(int lThreadId, IntPtr pvarloc, IntPtr pvarlocRoot, int swClass, out int plCookie);

    [PreserveSig]
    int Revoke(int lCookie);

    [PreserveSig]
    int OnNavigate(int lCookie, IntPtr pvarLoc);

    [PreserveSig]
    int OnActivated(int lCookie, short fActive);

    [PreserveSig]
    int FindWindowSW(
        [MarshalAs(UnmanagedType.Struct)] ref object? pvarLoc,
        [MarshalAs(UnmanagedType.Struct)] ref object? pvarLocRoot,
        int swClass,
        out int phwnd,
        int swfwOptions,
        [MarshalAs(UnmanagedType.IUnknown)] out object? ppdispOut);

    [PreserveSig]
    int OnCreated(int lCookie, IntPtr punk);

    [PreserveSig]
    int ProcessAttachDetach(short fAttach);
}

/// <summary>IShellBrowser（继承 IOleWindow；vtable 顺序严格按 shobjidl_core.h）。</summary>
[ComImport]
[Guid("000214E2-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellBrowser
{
    [PreserveSig]
    int GetWindow(out IntPtr phwnd);

    [PreserveSig]
    int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);

    [PreserveSig]
    int InsertMenusSB(IntPtr hmenuShared, IntPtr lpMenuWidths);

    [PreserveSig]
    int SetMenuSB(IntPtr hmenuShared, IntPtr holemenuRes, IntPtr hwndActiveObject);

    [PreserveSig]
    int RemoveMenusSB(IntPtr hmenuShared);

    [PreserveSig]
    int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string? pszStatusText);

    [PreserveSig]
    int EnableModelessSB([MarshalAs(UnmanagedType.Bool)] bool fEnable);

    [PreserveSig]
    int TranslateAcceleratorSB(IntPtr pmsg, ushort wID);

    [PreserveSig]
    int BrowseObject(IntPtr pidl, uint wFlags);

    [PreserveSig]
    int GetViewStateStream(uint grfMode, out IntPtr ppStrm);

    [PreserveSig]
    int GetControlWindow(uint id, out IntPtr phwnd);

    [PreserveSig]
    int SendControlMsg(uint id, uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr pret);

    [PreserveSig]
    int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object? ppshv);

    [PreserveSig]
    int OnViewWindowActive(IntPtr pshv);

    [PreserveSig]
    int SetToolbarItems(IntPtr lpButtons, uint nButtons, uint uFlags);
}

/// <summary>IFolderView（IID cde725b0-ccc9-4519-917e-325d72fab4ce）。</summary>
[ComImport]
[Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView
{
    [PreserveSig]
    int GetCurrentViewMode(out uint pViewMode);

    [PreserveSig]
    int SetCurrentViewMode(uint viewMode);

    [PreserveSig]
    int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    [PreserveSig]
    int Item(int iItemIndex, out IntPtr ppidl);

    [PreserveSig]
    int ItemCount(uint uFlags, out int pcItems);

    [PreserveSig]
    int Items(uint uFlags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    [PreserveSig]
    int GetSelectionMarkedItem(out int piItem);

    [PreserveSig]
    int GetFocusedItem(out int piItem);

    [PreserveSig]
    int GetItemPosition(IntPtr pidl, out POINT ppt);

    [PreserveSig]
    int GetSpacing(out POINT ppt);

    [PreserveSig]
    int GetDefaultSpacing(out POINT ppt);

    [PreserveSig]
    int GetAutoArrange();

    [PreserveSig]
    int SelectItem(int iItem, uint dwFlags);

    [PreserveSig]
    int SelectAndPositionItems(
        uint cidl,
        [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl,
        [In, MarshalAs(UnmanagedType.LPArray)] POINT[]? apt,
        uint dwFlags);
}

/// <summary>
/// IFolderView2（IID 1af3a467-214f-4298-908e-06b03e0b39f9）。
/// 为确保 COM 互操作 vtable 完整，这里显式重述 IFolderView 的全部基接口方法（不通过 C# 接口继承）。
/// </summary>
[ComImport]
[Guid("1AF3A467-214F-4298-908E-06B03E0B39F9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView2
{
    // ---- IFolderView 基接口方法 ----
    [PreserveSig]
    int GetCurrentViewMode(out uint pViewMode);

    [PreserveSig]
    int SetCurrentViewMode(uint viewMode);

    [PreserveSig]
    int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    [PreserveSig]
    int Item(int iItemIndex, out IntPtr ppidl);

    [PreserveSig]
    int ItemCount(uint uFlags, out int pcItems);

    [PreserveSig]
    int Items(uint uFlags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    [PreserveSig]
    int GetSelectionMarkedItem(out int piItem);

    [PreserveSig]
    int GetFocusedItem(out int piItem);

    [PreserveSig]
    int GetItemPosition(IntPtr pidl, out POINT ppt);

    [PreserveSig]
    int GetSpacing(out POINT ppt);

    [PreserveSig]
    int GetDefaultSpacing(out POINT ppt);

    [PreserveSig]
    int GetAutoArrange();

    [PreserveSig]
    int SelectItem(int iItem, uint dwFlags);

    [PreserveSig]
    int SelectAndPositionItems(
        uint cidl,
        [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl,
        [In, MarshalAs(UnmanagedType.LPArray)] POINT[]? apt,
        uint dwFlags);

    // ---- IFolderView2 方法 ----
    [PreserveSig]
    int SetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] bool fAscending);

    [PreserveSig]
    int GetGroupBy(IntPtr pkey, IntPtr pfAscending);

    [PreserveSig]
    int SetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr propvar);

    [PreserveSig]
    int GetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr ppropvar);

    [PreserveSig]
    int SetTileViewProperties(IntPtr pidl, IntPtr pszPropList);

    [PreserveSig]
    int SetExtendedTileViewProperties(IntPtr pidl, IntPtr pszPropList);

    [PreserveSig]
    int SetText(int iType, [MarshalAs(UnmanagedType.LPWStr)] string? pwszText);

    [PreserveSig]
    int SetCurrentFolderFlags(uint dwMask, uint dwFlags);

    [PreserveSig]
    int GetCurrentFolderFlags(out uint pdwFlags);

    [PreserveSig]
    int GetSortColumnCount(out int pcColumns);

    [PreserveSig]
    int SetSortColumns(IntPtr rgSortColumns, int cColumns);

    [PreserveSig]
    int GetSortColumns(IntPtr rgSortColumns, int cColumns);

    [PreserveSig]
    int GetItem(int iItem, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    [PreserveSig]
    int GetVisibleItem(int iStart, [MarshalAs(UnmanagedType.Bool)] bool fPrevious, out int piItem);

    [PreserveSig]
    int GetSelectedItem(int iStart, out int piItem);

    [PreserveSig]
    int GetSelection([MarshalAs(UnmanagedType.Bool)] bool fNoneImpliesFolder, out IntPtr ppsia);

    [PreserveSig]
    int GetSelectionState(IntPtr pidl, out uint pdwFlags);

    [PreserveSig]
    int InvokeVerbOnSelection(IntPtr pszVerb);

    [PreserveSig]
    int SetViewModeAndIconSize(int uViewMode, int iImageSize);

    [PreserveSig]
    int GetViewModeAndIconSize(out int uViewMode, out int iImageSize);

    [PreserveSig]
    int SetGroupSubsetCount(uint cVisibleRows);

    [PreserveSig]
    int GetGroupSubsetCount(out uint pcVisibleRows);

    [PreserveSig]
    int SetRedraw([MarshalAs(UnmanagedType.Bool)] bool fRedrawOn);

    [PreserveSig]
    int IsMoveInSameFolder();

    [PreserveSig]
    int DoRename();
}

/// <summary>IShellItem（IID 43826d1e-e718-42ee-bc55-a1e261c37bfe）。</summary>
[ComImport]
[Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [PreserveSig]
    int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);

    [PreserveSig]
    int GetParent(out IntPtr ppsi);

    [PreserveSig]
    int GetDisplayName(int sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string? ppszName);

    [PreserveSig]
    int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

    [PreserveSig]
    int Compare(IntPtr psi, uint hint, out int piOrder);
}

/// <summary>桌面窗口相关 Win32 P/Invoke。</summary>
internal static class DesktopNativeMethods
{
    public const uint WM_GETISHELLBROWSER = 0x0407;
    public const uint WM_COMMAND = 0x0111;
    public const uint WM_APP = 0x8000;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_HIDEWINDOW = 0x0080;
    public const uint SWP_NOOWNERZORDER = 0x0200;
    public const uint SWP_FRAMECHANGED = 0x0020;

    public static readonly IntPtr HWND_BOTTOM = new(1);
    public static readonly IntPtr HWND_TOP = new(0);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);

    public const uint GW_OWNER = 4;
    public const uint GW_HWNDPREV = 3;
    public const uint GW_HWNDNEXT = 2;

    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;

    public const uint WS_VISIBLE = 0x10000000;
    public const uint WS_CHILD = 0x40000000;
    public const uint WS_POPUP = 0x80000000;
    public const uint WS_CLIPSIBLINGS = 0x04000000;
    public const uint WS_CLIPCHILDREN = 0x02000000;

    public const uint WS_EX_TRANSPARENT = 0x00000020;
    public const uint WS_EX_NOACTIVATE = 0x08000000;
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_LAYERED = 0x00080000;

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr FindWindowW(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr FindWindowExW(IntPtr hWndParent, IntPtr hWndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassNameW(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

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
    public static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessageTimeoutW(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam,
        uint fuFlags,
        uint uTimeout,
        out IntPtr lpdwResult);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    // ---- 窗口区域（用于方案 A′ 的镂空边框 / 圆角裁剪） ----
    public const int RGN_AND = 1;
    public const int RGN_OR = 2;
    public const int RGN_XOR = 3;
    public const int RGN_DIFF = 4;

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    public static extern int CombineRgn(IntPtr hrgnDest, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int fnCombineMode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, [MarshalAs(UnmanagedType.Bool)] bool bRedraw);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, [MarshalAs(UnmanagedType.Bool)] bool bErase);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UpdateWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT point);

    // ---- 原生弹出菜单（桌面分组标题栏右键菜单） ----
    public const uint MF_STRING = 0x0;
    public const uint MF_GRAYED = 0x1;
    public const uint MF_DISABLED = 0x2;
    public const uint MF_SEPARATOR = 0x800;
    public const uint TPM_LEFTALIGN = 0x0;
    public const uint TPM_RIGHTBUTTON = 0x2;
    public const uint TPM_RETURNCMD = 0x100;

    [DllImport("user32.dll")]
    public static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, IntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    public static extern int TrackPopupMenuEx(
        IntPtr hmenu,
        uint fuFlags,
        int x,
        int y,
        IntPtr hwnd,
        IntPtr lptpm);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("shell32.dll")]
    public static extern uint ILGetSize(IntPtr pidl);

    // ---- 鼠标捕获与光标（M3.2 分组标题栏拖动 / 边缘缩放） ----
    public static readonly IntPtr IDC_ARROW = new(32512);
    public static readonly IntPtr IDC_SIZENWSE = new(32642);
    public static readonly IntPtr IDC_SIZEWE = new(32644);
    public static readonly IntPtr IDC_SIZENS = new(32645);
    public static readonly IntPtr IDC_SIZEALL = new(32646);

    [DllImport("user32.dll")]
    public static extern IntPtr SetCapture(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    public static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr lpCursorName);

    [DllImport("user32.dll")]
    public static extern IntPtr SetCursor(IntPtr hCursor);
}
