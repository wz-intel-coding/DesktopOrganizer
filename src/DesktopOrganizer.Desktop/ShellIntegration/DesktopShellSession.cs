using System.Runtime.InteropServices;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Desktop.ShellIntegration;

internal sealed record ShellDesktopItem(
    int Index,
    string? FilePath,
    string ItemKey,
    string DisplayName,
    bool IsFolder,
    POINT Position,
    int CellWidth,
    int CellHeight);

/// <summary>桌面壳层窗口定位与一次 COM 会话（枚举 / 移动图标），实现只读 + 挂载自身窗口，不反向写壳层。</summary>
internal sealed class DesktopShellSession : IDisposable
{
    /// <summary>系统虚拟图标（无文件系统路径）的 Key 前缀，后接 PIDL 字节的十六进制字符串。</summary>
    internal const string VirtualKeyPrefix = DesktopIconInfo.VirtualKeyPrefix;

    private readonly List<object> _comObjects = new();
    private readonly Dictionary<string, CachedIconMetadata> _metadataCache = new(StringComparer.Ordinal);
    private POINT? _cachedSpacing;
    private byte[] _pidlBuffer = new byte[1024];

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
            // 会话失效（典型为 Explorer 重启）：交由调用方重置缓存的会话
            throw new COMException("读取桌面图标数量失败。", hr);
        }

        var spacing = GetCachedSpacing();
        var cellWidth = spacing.X > 0 ? spacing.X : 115;
        var cellHeight = spacing.Y > 0 ? spacing.Y : 117;
        HashSet<string>? seenKeys = _metadataCache.Count > 0 ? new HashSet<string>(StringComparer.Ordinal) : null;

        for (int i = 0; i < count; i++)
        {
            hr = FolderView.Item(i, out IntPtr pidl);
            if (hr != 0)
            {
                throw new COMException($"读取桌面图标项失败（索引 {i}）。", hr);
            }

            try
            {
                hr = FolderView.GetItemPosition(pidl, out var position);
                if (hr != 0)
                {
                    throw new COMException($"读取桌面图标位置失败（索引 {i}）。", hr);
                }

                // 路径 / 名称 / 文件夹属性按 PIDL 内容缓存：仅新增、重命名等变化项才调用 IShellItem 解析，
                // 常态轮询每图标只需 Item + GetItemPosition 两次跨进程调用。
                var key = ComputeItemKey(pidl);
                seenKeys?.Add(key);
                if (!_metadataCache.TryGetValue(key, out var metadata))
                {
                    metadata = ReadMetadata(i);
                    _metadataCache[key] = metadata;
                }

                items.Add(new ShellDesktopItem(
                    i,
                    metadata.FilePath,
                    string.IsNullOrWhiteSpace(metadata.FilePath) ? VirtualKeyPrefix + key : metadata.FilePath!,
                    metadata.DisplayName,
                    metadata.IsFolder,
                    position,
                    cellWidth,
                    cellHeight));
            }
            finally
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }

        if (seenKeys is not null && seenKeys.Count != _metadataCache.Count)
        {
            foreach (var staleKey in _metadataCache.Keys.Where(key => !seenKeys.Contains(key)).ToList())
            {
                _metadataCache.Remove(staleKey);
            }
        }

        return items;
    }

    /// <summary>按图标 Key（文件路径或 shell:&lt;PIDL 十六进制&gt;）移动图标位置。</summary>
    public int MoveItemByKey(string itemKey, POINT targetViewPoint)
    {
        if (string.IsNullOrWhiteSpace(itemKey))
        {
            return unchecked((int)0x80070057);
        }

        int hr = FolderView.ItemCount(ShellConstants.SVGIO_ALLVIEW, out int count);
        if (hr != 0)
        {
            return hr;
        }

        var isVirtualKey = itemKey.StartsWith(VirtualKeyPrefix, StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            if (isVirtualKey)
            {
                // 虚拟图标（回收站 / 此电脑等）没有文件系统路径：直接按 PIDL 字节匹配，复用同一 PIDL 移动
                if (FolderView.Item(i, out IntPtr pidl) != 0)
                {
                    continue;
                }

                try
                {
                    var key = VirtualKeyPrefix + ComputeItemKey(pidl);
                    if (!string.Equals(key, itemKey, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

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
            else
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

                if (!string.Equals(path, itemKey, StringComparison.OrdinalIgnoreCase))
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
        _metadataCache.Clear();
    }

    private CachedIconMetadata ReadMetadata(int index)
    {
        string? filePath = null;
        var displayName = string.Empty;
        var isFolder = false;

        Guid itemIid = ShellGuids.IID_IShellItem;
        int hr = FolderView.GetItem(index, ref itemIid, out object? itemObject);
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

        return new CachedIconMetadata(filePath, displayName, isFolder);
    }

    private string ComputeItemKey(IntPtr pidl)
    {
        int size = (int)DesktopNativeMethods.ILGetSize(pidl);
        if (size <= 0)
        {
            return "empty";
        }

        if (_pidlBuffer.Length < size)
        {
            _pidlBuffer = new byte[size];
        }

        Marshal.Copy(pidl, _pidlBuffer, 0, size);
        return Convert.ToHexString(_pidlBuffer, 0, size);
    }

    private POINT GetCachedSpacing()
    {
        if (_cachedSpacing is { } cached)
        {
            return cached;
        }

        POINT spacing = default;
        if (FolderView.GetSpacing(out spacing) == 0 && spacing.X > 0 && spacing.Y > 0)
        {
            _cachedSpacing = spacing;
        }

        return spacing;
    }

    private sealed record CachedIconMetadata(string? FilePath, string DisplayName, bool IsFolder);
}
