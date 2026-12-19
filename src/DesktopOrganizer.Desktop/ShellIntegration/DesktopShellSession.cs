using System.Runtime.InteropServices;

namespace DesktopOrganizer.Desktop.ShellIntegration;

internal sealed record ShellDesktopItem(
    int Index,
    string? FilePath,
    string DisplayName,
    bool IsFolder,
    POINT Position,
    int CellWidth,
    int CellHeight);

/// <summary>桌面壳层窗口定位与一次 COM 会话（枚举 / 移动图标），实现只读 + 挂载自身窗口，不反向写壳层。</summary>
internal sealed class DesktopShellSession : IDisposable
{
    private readonly List<object> _comObjects = new();

    public IFolderView2 FolderView { get; }

    public IntPtr ShellWindowHandle { get; }

    private DesktopShellSession(IFolderView2 folderView, IntPtr shellWindowHandle, List<object> comObjects)
    {
        FolderView = folderView;
        ShellWindowHandle = shellWindowHandle;
        _comObjects = comObjects;
    }

    public static IntPtr FindProgman() => DesktopNativeMethods.FindWindowW("Progman", null);

    public static IntPtr FindDefView() =>
        DesktopNativeMethods.FindWindowExW(FindProgman(), IntPtr.Zero, "SHELLDLL_DefView", null);

    public static IntPtr FindListView(IntPtr defView) =>
        DesktopNativeMethods.FindWindowExW(defView, IntPtr.Zero, "SysListView32", null);

    public static bool TryGetListViewOrigin(out POINT origin)
    {
        origin = default;
        var defView = FindDefView();
        if (defView == IntPtr.Zero)
        {
            return false;
        }

        var listView = FindListView(defView);
        if (listView == IntPtr.Zero || !DesktopNativeMethods.GetWindowRect(listView, out var rect))
        {
            return false;
        }

        origin = new POINT { X = rect.Left, Y = rect.Top };
        return true;
    }

    public static DesktopShellSession Open()
    {
        var shellWindowsType = Type.GetTypeFromCLSID(ShellGuids.CLSID_ShellWindows)
            ?? throw new InvalidOperationException("CLSID_ShellWindows 不可用。");
        var shellWindowsObject = Activator.CreateInstance(shellWindowsType)
            ?? throw new InvalidOperationException("无法创建 ShellWindows 对象。");
        var comObjects = new List<object> { shellWindowsObject };

        var shellWindows = (IShellWindows)shellWindowsObject;
        object? location = null;
        object? root = null;
        int hr = shellWindows.FindWindowSW(
            ref location,
            ref root,
            ShellConstants.SWC_DESKTOP,
            out int hwnd,
            ShellConstants.SWFO_NEEDDISPATCH,
            out object? dispatch);
        if (hr != 0 || dispatch is null)
        {
            throw new COMException("获取桌面 Shell 窗口失败。", hr);
        }

        comObjects.Add(dispatch);
        var provider = (IOleServiceProvider)dispatch;
        Guid serviceId = ShellGuids.SID_STopLevelBrowser;
        Guid browserIid = new("000214E2-0000-0000-C000-000000000046");
        hr = provider.QueryService(ref serviceId, ref browserIid, out object? browserObject);
        if (hr != 0 || browserObject is null)
        {
            throw new COMException("获取 IShellBrowser 失败。", hr);
        }

        comObjects.Add(browserObject);
        var browser = (IShellBrowser)browserObject;
        hr = browser.QueryActiveShellView(out object? viewObject);
        if (hr != 0 || viewObject is null)
        {
            throw new COMException("获取桌面活动 Shell 视图失败。", hr);
        }

        comObjects.Add(viewObject);
        var folderView = (IFolderView2)viewObject;
        return new DesktopShellSession(folderView, hwnd, comObjects);
    }

    public List<ShellDesktopItem> EnumerateItems()
    {
        var items = new List<ShellDesktopItem>();
        int hr = FolderView.ItemCount(ShellConstants.SVGIO_ALLVIEW, out int count);
        if (hr != 0)
        {
            return items;
        }

        FolderView.GetSpacing(out var spacing);
        var cellWidth = spacing.X > 0 ? spacing.X : 115;
        var cellHeight = spacing.Y > 0 ? spacing.Y : 117;

        for (int i = 0; i < count; i++)
        {
            string? filePath = null;
            var displayName = string.Empty;
            var isFolder = false;

            Guid itemIid = ShellGuids.IID_IShellItem;
            hr = FolderView.GetItem(i, ref itemIid, out object? itemObject);
            if (hr == 0 && itemObject is IShellItem item)
            {
                if (item.GetDisplayName(ShellConstants.SIGDN_FILESYSPATH, out var path) == 0)
                {
                    filePath = string.IsNullOrEmpty(path) ? null : path;
                }

                item.GetDisplayName(ShellConstants.SIGDN_NORMALDISPLAY, out var display);
                displayName = display ?? string.Empty;
                if (item.GetAttributes(ShellConstants.SFGAO_FOLDER, out uint attributes) == 0)
                {
                    isFolder = (attributes & ShellConstants.SFGAO_FOLDER) != 0;
                }
            }

            if (itemObject is not null && Marshal.IsComObject(itemObject))
            {
                Marshal.FinalReleaseComObject(itemObject);
            }

            POINT position = default;
            if (FolderView.Item(i, out IntPtr pidl) == 0)
            {
                FolderView.GetItemPosition(pidl, out position);
                Marshal.FreeCoTaskMem(pidl);
            }

            items.Add(new ShellDesktopItem(i, filePath, displayName, isFolder, position, cellWidth, cellHeight));
        }

        return items;
    }

    public int MoveItemByFilePath(string filePath, POINT targetViewPoint)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return unchecked((int)0x80070057);
        }

        int hr = FolderView.ItemCount(ShellConstants.SVGIO_ALLVIEW, out int count);
        if (hr != 0)
        {
            return hr;
        }

        for (int i = 0; i < count; i++)
        {
            Guid itemIid = ShellGuids.IID_IShellItem;
            hr = FolderView.GetItem(i, ref itemIid, out object? itemObject);
            string? path = null;
            if (hr == 0 && itemObject is IShellItem item)
            {
                item.GetDisplayName(ShellConstants.SIGDN_FILESYSPATH, out path);
            }

            if (itemObject is not null && Marshal.IsComObject(itemObject))
            {
                Marshal.FinalReleaseComObject(itemObject);
            }

            if (!string.Equals(path, filePath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (FolderView.Item(i, out IntPtr pidl) != 0)
            {
                return unchecked((int)0x80004005);
            }

            try
            {
                return FolderView.SelectAndPositionItems(
                    1,
                    new[] { pidl },
                    new[] { targetViewPoint },
                    ShellConstants.SVSI_POSITIONITEM | ShellConstants.SVSI_NOTAKEFOCUS);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }

        return unchecked((int)0x80070002);
    }

    public void Dispose()
    {
        for (int i = _comObjects.Count - 1; i >= 0; i--)
        {
            try
            {
                if (Marshal.IsComObject(_comObjects[i]))
                {
                    Marshal.FinalReleaseComObject(_comObjects[i]);
                }
            }
            catch (Exception)
            {
                // 释放失败忽略
            }
        }

        _comObjects.Clear();
    }
}
