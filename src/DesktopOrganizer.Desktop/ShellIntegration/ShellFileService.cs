using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Desktop.ShellIntegration;

/// <summary>
/// M3.7 Windows Shell 文件操作：打开、打开所在位置、重命名、删除到回收站。
/// 删除必须进入 Windows 回收站（FOF_ALLOWUNDO），禁止永久删除。
/// </summary>
public sealed class ShellFileService : IShellFileService
{
    private const uint FoDelete = 0x0003;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoErrorUi = 0x0400;

    private readonly IAppLogger? _logger;

    public ShellFileService(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public void Open(string filePath)
    {
        EnsureFileSystemPath(filePath, nameof(filePath));

        if (!File.Exists(filePath) && !Directory.Exists(filePath))
        {
            throw new FileNotFoundException("要打开的项目不存在。", filePath);
        }

        Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
        _logger?.Info($"打开桌面项目：{filePath}");
    }

    public void OpenContainingFolder(string filePath)
    {
        EnsureFileSystemPath(filePath, nameof(filePath));

        if (!File.Exists(filePath) && !Directory.Exists(filePath))
        {
            throw new FileNotFoundException("要定位的项目不存在。", filePath);
        }

        // explorer /select：打开所在目录并选中该文件（对文件夹则打开父级并选中该文件夹）
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"") { UseShellExecute = true });
        _logger?.Info($"打开所在位置：{filePath}");
    }

    public Task RenameAsync(string filePath, string newName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureFileSystemPath(filePath, nameof(filePath));

        if (string.IsNullOrWhiteSpace(newName))
        {
            throw new ArgumentException("新名称不能为空。", nameof(newName));
        }

        var trimmed = newName.Trim();
        if (trimmed is "." or ".." || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("新名称包含非法字符。", nameof(newName));
        }

        var parent = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(parent))
        {
            throw new InvalidOperationException("无法确定项目所在目录。");
        }

        var targetPath = Path.Combine(parent, trimmed);
        if (string.Equals(filePath, targetPath, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            throw new IOException($"目标名称已存在：{trimmed}");
        }

        if (Directory.Exists(filePath))
        {
            Directory.Move(filePath, targetPath);
        }
        else if (File.Exists(filePath))
        {
            File.Move(filePath, targetPath);
        }
        else
        {
            throw new FileNotFoundException("要重命名的项目不存在。", filePath);
        }

        _logger?.Info($"重命名桌面项目：{filePath} → {targetPath}");
        return Task.CompletedTask;
    }

    public Task DeleteToRecycleBinAsync(string filePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureFileSystemPath(filePath, nameof(filePath));

        if (!File.Exists(filePath) && !Directory.Exists(filePath))
        {
            throw new FileNotFoundException("要删除的项目不存在。", filePath);
        }

        // SHFileOperationW 的 pFrom 必须是双 null 结尾的宽字符串；FOF_ALLOWUNDO 保证进入回收站
        IntPtr fromBuffer = Marshal.StringToHGlobalUni(filePath + "\0");
        try
        {
            var operation = new ShFileOperationW
            {
                hwnd = IntPtr.Zero,
                wFunc = FoDelete,
                pFrom = fromBuffer,
                pTo = IntPtr.Zero,
                fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi
            };
            int result = SHFileOperationW(ref operation);
            if (result != 0)
            {
                throw new IOException($"删除到回收站失败（错误码 {result}）：{filePath}");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(fromBuffer);
        }

        _logger?.Info($"已删除到回收站：{filePath}");
        return Task.CompletedTask;
    }

    /// <summary>校验路径非空且不是系统虚拟图标 Key（shell:&lt;PIDL&gt;），虚拟图标不支持文件操作。</summary>
    private static void EnsureFileSystemPath(string filePath, string paramName)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("文件路径不能为空。", paramName);
        }

        if (filePath.StartsWith(DesktopIconInfo.VirtualKeyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("系统虚拟图标（回收站、此电脑等）不支持文件操作。");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShFileOperationW
    {
        public IntPtr hwnd;

        public uint wFunc;

        public IntPtr pFrom;

        public IntPtr pTo;

        public ushort fFlags;

        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;

        public IntPtr hNameMappings;

        public IntPtr lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOperationW lpFileOp);
}
