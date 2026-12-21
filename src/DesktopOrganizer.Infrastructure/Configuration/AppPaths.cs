namespace DesktopOrganizer.Infrastructure.Configuration;

/// <summary>应用本地数据路径约定（%AppData%\DesktopOrganizer\）。</summary>
public sealed class AppPaths
{
    public string RootDirectory { get; }

    public string DatabasePath => Path.Combine(RootDirectory, "desktop.db");

    public string ConfigPath => Path.Combine(RootDirectory, "config.json");

    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public string CacheDirectory => Path.Combine(RootDirectory, "cache");

    public string SessionLockPath => Path.Combine(CacheDirectory, "session.lock");

    public string WallpapersDirectory => Path.Combine(RootDirectory, "wallpapers");

    public string DdwWallpapersDirectory => Path.Combine(WallpapersDirectory, "ddw");

    public string LocalWallpaperEngineDirectory => Path.Combine(WallpapersDirectory, "wallpaper-engine");

    public string WallpaperCacheDirectory => Path.Combine(CacheDirectory, "wallpapers");

    public string WallpaperStatePath => Path.Combine(WallpapersDirectory, "state.json");

    public AppPaths(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new ArgumentException("数据根目录不能为空。", nameof(rootDirectory));
        }

        RootDirectory = rootDirectory;
    }

    public static AppPaths CreateDefault()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new AppPaths(Path.Combine(appData, "DesktopOrganizer"));
    }

    /// <summary>创建数据根目录、日志目录、缓存目录与壁纸目录。</summary>
    public void EnsureDirectories()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(WallpapersDirectory);
        Directory.CreateDirectory(DdwWallpapersDirectory);
        Directory.CreateDirectory(LocalWallpaperEngineDirectory);
        Directory.CreateDirectory(WallpaperCacheDirectory);
    }
}
