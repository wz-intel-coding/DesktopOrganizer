using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Wallpapers.Abstractions;

namespace DesktopOrganizer.Wallpapers.Ddw;

/// <summary>
/// M6.1 DDW 动态壁纸提供者：管理本地 DDW 主题库（导入 / 扫描 / 删除），
/// 按系统时间选择时段图片并通过 <see cref="IDesktopWallpaperService"/> 设置桌面壁纸。
/// </summary>
public sealed class DdwWallpaperProvider : IWallpaperProvider
{
    private readonly string _libraryDirectory;
    private readonly string _cacheDirectory;
    private readonly IDesktopWallpaperService _wallpaperService;
    private readonly IAppLogger? _logger;

    public DdwWallpaperProvider(
        string libraryDirectory,
        string cacheDirectory,
        IDesktopWallpaperService wallpaperService,
        IAppLogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(libraryDirectory))
        {
            throw new ArgumentException("DDW 主题库目录不能为空。", nameof(libraryDirectory));
        }

        if (string.IsNullOrWhiteSpace(cacheDirectory))
        {
            throw new ArgumentException("壁纸缓存目录不能为空。", nameof(cacheDirectory));
        }

        _libraryDirectory = libraryDirectory;
        _cacheDirectory = cacheDirectory;
        _wallpaperService = wallpaperService ?? throw new ArgumentNullException(nameof(wallpaperService));
        _logger = logger;
    }

    public string Id => "ddw";

    public string DisplayName => "DDW 动态壁纸";

    public string LibraryDirectory => _libraryDirectory;

    public Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => ScanCore(cancellationToken), cancellationToken);

    public Task<WallpaperItem> ImportAsync(string sourceDdwPath, CancellationToken cancellationToken = default) =>
        Task.Run(() => ImportCore(sourceDdwPath, cancellationToken), cancellationToken);

    public async Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default) =>
        await ApplyAtAsync(item, DateTime.Now, cancellationToken);

    /// <summary>按指定本地时间应用 DDW 主题（供定时切换与测试使用），返回本次选中的时段与图片信息。</summary>
    public Task<DdwSelection> ApplyAtAsync(WallpaperItem item, DateTime localTime, CancellationToken cancellationToken = default) =>
        Task.Run(() => ApplyAtCore(item, localTime, cancellationToken), cancellationToken);

    public Task RemoveAsync(WallpaperItem item, CancellationToken cancellationToken = default) =>
        Task.Run(() => RemoveCore(item, cancellationToken), cancellationToken);

    /// <summary>读取指定 DDW 条目在当前时间的选择信息（不设置壁纸）。</summary>
    public static DdwSelection SelectAt(WallpaperItem item, DateTime localTime)
    {
        ArgumentNullException.ThrowIfNull(item);
        var theme = DdwThemeParser.Parse(item.SourcePath);
        return DdwTimeSelector.Select(theme, localTime);
    }

    private IReadOnlyList<WallpaperItem> ScanCore(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_libraryDirectory))
        {
            return Array.Empty<WallpaperItem>();
        }

        var items = new List<WallpaperItem>();
        foreach (var file in Directory.EnumerateFiles(_libraryDirectory, "*.ddw", SearchOption.TopDirectoryOnly)
                     .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var theme = DdwThemeParser.Parse(file);
                var previewPath = EnsurePreview(file, theme);
                items.Add(BuildItem(file, theme, previewPath));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                _logger?.Warn($"跳过无法解析的 DDW 主题 {Path.GetFileName(file)}：{ex.Message}");
            }
        }

        return items;
    }

    private WallpaperItem ImportCore(string sourceDdwPath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sourceDdwPath))
        {
            throw new ArgumentException("DDW 文件路径不能为空。", nameof(sourceDdwPath));
        }

        if (!string.Equals(Path.GetExtension(sourceDdwPath), ".ddw", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("仅支持导入 .ddw 格式的动态壁纸主题。");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var theme = DdwThemeParser.Parse(sourceDdwPath);
        Directory.CreateDirectory(_libraryDirectory);

        var fileName = Path.GetFileName(sourceDdwPath);
        var targetPath = Path.Combine(_libraryDirectory, fileName);
        var sourceFullPath = Path.GetFullPath(sourceDdwPath);
        var targetFullPath = Path.GetFullPath(targetPath);
        if (!string.Equals(sourceFullPath, targetFullPath, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourceFullPath, targetFullPath, overwrite: true);
        }

        var itemId = Path.GetFileNameWithoutExtension(targetPath);
        DeleteCachedFiles(itemId, keepPath: null);
        var previewPath = EnsurePreview(targetPath, theme);
        _logger?.Info($"已导入 DDW 主题：{theme.DisplayName}（{targetPath}）");
        return BuildItem(targetPath, theme, previewPath);
    }

    private DdwSelection ApplyAtCore(WallpaperItem item, DateTime localTime, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Source != WallpaperSource.Ddw)
        {
            throw new ArgumentException("该壁纸条目不是 DDW 主题。", nameof(item));
        }

        if (!File.Exists(item.SourcePath))
        {
            throw new FileNotFoundException("DDW 主题文件不存在。", item.SourcePath);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var theme = DdwThemeParser.Parse(item.SourcePath);
        var selection = DdwTimeSelector.Select(theme, localTime);
        var safeId = SanitizeFileId(item.Id);
        var extension = Path.GetExtension(selection.EntryName);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".img";
        }

        var cacheDirectory = Path.Combine(_cacheDirectory, "ddw");
        var activePath = Path.Combine(
            cacheDirectory,
            $"{safeId}_active_{selection.ImageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)}{extension}");
        if (!File.Exists(activePath))
        {
            DdwThemeParser.ExtractEntry(item.SourcePath, selection.EntryName, activePath);
        }

        DeleteCachedFiles(item.Id, keepPath: activePath, activeOnly: true);
        _wallpaperService.SetWallpaper(activePath);
        _logger?.Info(
            $"已应用 DDW 壁纸：{theme.DisplayName}（{DdwTimeSelector.GetPeriodDisplayName(selection.Period)} " +
            $"第 {selection.SlotIndex + 1}/{selection.SlotCount} 张，下次切换 {selection.NextTransitionLocal:HH:mm}）");
        return selection;
    }

    private void RemoveCore(WallpaperItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Source != WallpaperSource.Ddw)
        {
            throw new ArgumentException("该壁纸条目不是 DDW 主题。", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (File.Exists(item.SourcePath))
        {
            File.Delete(item.SourcePath);
        }

        // 保留已应用到桌面的 active 缓存图片，避免删除主题后当前壁纸引用失效；仅清理预览图
        var cacheDirectory = Path.Combine(_cacheDirectory, "ddw");
        if (Directory.Exists(cacheDirectory))
        {
            var safeId = SanitizeFileId(item.Id);
            foreach (var file in Directory.EnumerateFiles(cacheDirectory, $"{safeId}_preview*"))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger?.Debug($"删除 DDW 预览缓存失败（{file}）：{ex.Message}");
                }
            }
        }

        _logger?.Info($"已删除 DDW 主题：{item.Name}");
    }

    private string? EnsurePreview(string ddwPath, DdwTheme theme)
    {
        var previewSlot = theme.DayImages.FirstOrDefault()
                          ?? theme.SunriseImages.FirstOrDefault()
                          ?? theme.SunsetImages.FirstOrDefault()
                          ?? theme.NightImages.FirstOrDefault();
        if (previewSlot is null)
        {
            return null;
        }

        var safeId = SanitizeFileId(Path.GetFileNameWithoutExtension(ddwPath));
        var extension = Path.GetExtension(previewSlot.EntryName);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".img";
        }

        var previewPath = Path.Combine(_cacheDirectory, "ddw", $"{safeId}_preview{extension}");
        if (!File.Exists(previewPath))
        {
            try
            {
                DdwThemeParser.ExtractEntry(ddwPath, previewSlot.EntryName, previewPath);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                _logger?.Warn($"提取 DDW 预览图失败（{Path.GetFileName(ddwPath)}）：{ex.Message}");
                return null;
            }
        }

        return previewPath;
    }

    private void DeleteCachedFiles(string itemId, string? keepPath, bool activeOnly = false)
    {
        var cacheDirectory = Path.Combine(_cacheDirectory, "ddw");
        if (!Directory.Exists(cacheDirectory))
        {
            return;
        }

        var safeId = SanitizeFileId(itemId);
        var pattern = activeOnly ? $"{safeId}_active_*" : $"{safeId}_*";
        foreach (var file in Directory.EnumerateFiles(cacheDirectory, pattern))
        {
            if (keepPath is not null &&
                string.Equals(Path.GetFullPath(file), Path.GetFullPath(keepPath), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger?.Debug($"删除 DDW 缓存文件失败（{file}）：{ex.Message}");
            }
        }
    }

    private static WallpaperItem BuildItem(string ddwPath, DdwTheme theme, string? previewPath) =>
        new()
        {
            Id = Path.GetFileNameWithoutExtension(ddwPath),
            Name = theme.DisplayName,
            PreviewPath = previewPath,
            Description = string.IsNullOrWhiteSpace(theme.ImageCredits) ? null : $"图片署名：{theme.ImageCredits}",
            Type = "DDW",
            SourcePath = ddwPath,
            Source = WallpaperSource.Ddw,
            IsInstalled = true
        };

    private static string SanitizeFileId(string itemId)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = itemId.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray();
        return new string(chars);
    }
}
