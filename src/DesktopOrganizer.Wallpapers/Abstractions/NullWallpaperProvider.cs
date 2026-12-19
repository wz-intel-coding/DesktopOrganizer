namespace DesktopOrganizer.Wallpapers.Abstractions;

/// <summary>V1 空实现：不扫描、不应用任何壁纸。</summary>
public sealed class NullWallpaperProvider : IWallpaperProvider
{
    public string Id => "null";

    public string DisplayName => "未启用";

    public Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<WallpaperItem>>(Array.Empty<WallpaperItem>());

    public Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
