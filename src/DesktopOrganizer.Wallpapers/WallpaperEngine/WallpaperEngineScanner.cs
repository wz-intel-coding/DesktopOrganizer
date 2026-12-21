using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Wallpapers.Abstractions;
using Microsoft.Win32;

namespace DesktopOrganizer.Wallpapers.WallpaperEngine;

/// <summary>
/// M6.2 Wallpaper Engine 本地资源扫描：定位 Steam 库目录 → 扫描
/// <c>steamapps\workshop\content\431960\*</c>，读取每个资源的 project.json 与预览图。
/// 只解析索引与元数据，不解析渲染 Scene / .pkg。
/// </summary>
public static class WallpaperEngineScanner
{
    public const string WallpaperEngineAppId = "431960";

    private static readonly Regex LibraryPathRegex = new(
        "\"path\"\\s+\"([^\"]+)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>自动定位所有 Steam 库根目录（读取 HKCU SteamPath 与 libraryfolders.vdf）。</summary>
    public static IReadOnlyList<string> FindSteamLibraries()
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddLibrary(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            try
            {
                var fullPath = Path.GetFullPath(path.Replace("\\\\", "\\"));
                if (Directory.Exists(fullPath) && seen.Add(fullPath))
                {
                    results.Add(fullPath);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // 忽略非法路径
            }
        }

        string? steamRoot = null;
        try
        {
            steamRoot = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException)
        {
            // 忽略注册表读取失败
        }

        if (string.IsNullOrWhiteSpace(steamRoot))
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam")
            };
            steamRoot = candidates.FirstOrDefault(Directory.Exists);
        }

        AddLibrary(steamRoot);
        if (!string.IsNullOrWhiteSpace(steamRoot))
        {
            var libraryFoldersPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (File.Exists(libraryFoldersPath))
            {
                try
                {
                    var text = File.ReadAllText(libraryFoldersPath);
                    foreach (Match match in LibraryPathRegex.Matches(text))
                    {
                        AddLibrary(match.Groups[1].Value);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 忽略 libraryfolders.vdf 读取失败
                }
            }
        }

        return results;
    }

    /// <summary>所有 Steam 库中的 Wallpaper Engine 创意工坊目录。</summary>
    public static IReadOnlyList<string> FindWorkshopDirectories()
    {
        var directories = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in FindSteamLibraries())
        {
            var workshop = Path.Combine(library, "steamapps", "workshop", "content", WallpaperEngineAppId);
            if (Directory.Exists(workshop) && seen.Add(workshop))
            {
                directories.Add(workshop);
            }
        }

        return directories;
    }

    /// <summary>定位 Wallpaper Engine 可执行文件（优先 wallpaper64.exe）。</summary>
    public static string? FindExecutable()
    {
        foreach (var library in FindSteamLibraries())
        {
            var installDir = Path.Combine(library, "steamapps", "common", "wallpaper_engine");
            foreach (var exeName in new[] { "wallpaper64.exe", "wallpaper32.exe" })
            {
                var exePath = Path.Combine(installDir, exeName);
                if (File.Exists(exePath))
                {
                    return exePath;
                }
            }
        }

        return null;
    }

    /// <summary>扫描单个 Wallpaper Engine 创意工坊目录。</summary>
    public static IReadOnlyList<WallpaperItem> ScanWorkshopDirectory(string workshopDirectory, IAppLogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(workshopDirectory) || !Directory.Exists(workshopDirectory))
        {
            return Array.Empty<WallpaperItem>();
        }

        var items = new List<WallpaperItem>();
        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(workshopDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.Warn($"扫描 Wallpaper Engine 目录失败（{workshopDirectory}）：{ex.Message}");
            return Array.Empty<WallpaperItem>();
        }

        foreach (var directory in directories)
        {
            var projectPath = Path.Combine(directory, "project.json");
            if (!File.Exists(projectPath))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(projectPath), JsonOptions);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var id = Path.GetFileName(directory);
                var title = ReadString(root, "title");
                var type = ReadString(root, "type");
                var previewName = ReadString(root, "preview");
                var previewPath = ResolvePreviewPath(directory, previewName);

                items.Add(new WallpaperItem
                {
                    Id = id,
                    Name = string.IsNullOrWhiteSpace(title) ? id : title.Trim(),
                    PreviewPath = previewPath,
                    Description = ReadString(root, "description"),
                    Type = string.IsNullOrWhiteSpace(type) ? "unknown" : type.Trim(),
                    SourcePath = projectPath,
                    Source = WallpaperSource.WallpaperEngine,
                    IsInstalled = true
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                logger?.Warn($"跳过无法解析的 Wallpaper Engine 项目 {Path.GetFileName(directory)}：{ex.Message}");
            }
        }

        return items
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? ResolvePreviewPath(string directory, string? previewName)
    {
        if (string.IsNullOrWhiteSpace(previewName))
        {
            return null;
        }

        try
        {
            var rootPath = Path.GetFullPath(directory);
            var candidatePath = Path.GetFullPath(Path.Combine(rootPath, previewName));
            // preview 字段来自第三方 project.json，必须仍位于该资源目录内，拒绝相对越界与绝对路径
            var rootPrefix = Path.EndsInDirectorySeparator(rootPath)
                ? rootPath
                : rootPath + Path.DirectorySeparatorChar;
            if (!candidatePath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(candidatePath))
            {
                return null;
            }

            return candidatePath;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? ReadString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }
}
