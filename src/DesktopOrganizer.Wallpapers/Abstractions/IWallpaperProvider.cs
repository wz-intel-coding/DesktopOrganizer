namespace DesktopOrganizer.Wallpapers.Abstractions;

/// <summary>壁纸来源。</summary>
public enum WallpaperSource
{
    Ddw,
    WallpaperEngine
}

/// <summary>壁纸条目（名称、预览图、类型、路径、来源、是否已安装）。</summary>
public sealed class WallpaperItem
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? PreviewPath { get; init; }

    /// <summary>可选说明（DDW 图片署名 / Wallpaper Engine 项目描述等）。</summary>
    public string? Description { get; init; }

    /// <summary>DDW / Scene / Video / Web 等。</summary>
    public string Type { get; init; } = string.Empty;

    public string SourcePath { get; init; } = string.Empty;

    public WallpaperSource Source { get; init; }

    public bool IsInstalled { get; init; }
}

/// <summary>壁纸提供者接口：M6 起由 DDW 动态壁纸与 Wallpaper Engine 本地资源实现并注册到运行时。</summary>
public interface IWallpaperProvider
{
    string Id { get; }

    string DisplayName { get; }

    Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default);

    Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default);
}
