using System.Diagnostics;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Wallpapers.Abstractions;

namespace DesktopOrganizer.Wallpapers.WallpaperEngine;

/// <summary>
/// M6.2 Wallpaper Engine 资源提供者：扫描本地创意工坊资源；应用壁纸时调用官方命令行
/// <c>wallpaper64.exe -control openWallpaper -file "&lt;project.json&gt;"</c>，由 Wallpaper Engine 负责实际播放。
/// </summary>
public sealed class WallpaperEngineProvider : IWallpaperProvider
{
    private readonly IReadOnlyList<string>? _workshopDirectories;
    private readonly string? _executablePath;
    private readonly Action<ProcessStartInfo>? _processStarter;
    private readonly IAppLogger? _logger;
    private readonly string? _localLibraryDirectory;

    public WallpaperEngineProvider(
        IReadOnlyList<string>? workshopDirectories = null,
        string? executablePath = null,
        Action<ProcessStartInfo>? processStarter = null,
        IAppLogger? logger = null,
        string? localLibraryDirectory = null)
    {
        _workshopDirectories = workshopDirectories;
        _executablePath = executablePath;
        _processStarter = processStarter;
        _logger = logger;
        _localLibraryDirectory = localLibraryDirectory;
    }

    public string Id => "wallpaper-engine";

    public string DisplayName => "Wallpaper Engine";

    public IReadOnlyList<string> ResolveWorkshopDirectories() =>
        _workshopDirectories ?? WallpaperEngineScanner.FindWorkshopDirectories();

    /// <summary>扫描根目录：优先软件本地壁纸库（wallpapers\wallpaper-engine），再合并 Steam 创意工坊目录。</summary>
    public IReadOnlyList<string> ResolveScanDirectories()
    {
        var directories = new List<string>();
        if (!string.IsNullOrWhiteSpace(_localLibraryDirectory))
        {
            directories.Add(_localLibraryDirectory);
        }

        foreach (var directory in ResolveWorkshopDirectories())
        {
            if (!directories.Contains(directory, StringComparer.OrdinalIgnoreCase))
            {
                directories.Add(directory);
            }
        }

        return directories;
    }

    public string? ResolveExecutablePath() =>
        _executablePath ?? WallpaperEngineScanner.FindExecutable();

    public Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var items = new List<WallpaperItem>();
            foreach (var directory in ResolveScanDirectories())
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var item in WallpaperEngineScanner.ScanWorkshopDirectory(directory, _logger))
                {
                    // 按资源 Id 去重：本地壁纸库优先于 Steam 创意工坊中的同名资源
                    if (seen.Add(item.Id))
                    {
                        items.Add(item);
                    }
                }
            }

            return (IReadOnlyList<WallpaperItem>)items
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, cancellationToken);

    public Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            ArgumentNullException.ThrowIfNull(item);
            if (item.Source != WallpaperSource.WallpaperEngine)
            {
                throw new ArgumentException("该壁纸条目不是 Wallpaper Engine 资源。", nameof(item));
            }

            if (!File.Exists(item.SourcePath))
            {
                throw new FileNotFoundException("Wallpaper Engine 项目文件不存在。", item.SourcePath);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var executablePath = ResolveExecutablePath();
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            {
                throw new InvalidOperationException(
                    "未找到 Wallpaper Engine 可执行文件（wallpaper64.exe）。请确认已安装 Wallpaper Engine。");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-control");
            startInfo.ArgumentList.Add("openWallpaper");
            startInfo.ArgumentList.Add("-file");
            startInfo.ArgumentList.Add(item.SourcePath);

            if (_processStarter is not null)
            {
                _processStarter(startInfo);
            }
            else
            {
                Process.Start(startInfo);
            }

            _logger?.Info($"已调用 Wallpaper Engine 打开壁纸：{item.Name}（{item.SourcePath}）");
        }, cancellationToken);
}
