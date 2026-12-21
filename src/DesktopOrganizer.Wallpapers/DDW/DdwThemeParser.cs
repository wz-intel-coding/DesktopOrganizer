using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace DesktopOrganizer.Wallpapers.Ddw;

/// <summary>
/// M6.1 DDW 文件解析器：支持两种主题来源：
/// 1. <c>.ddw</c> 压缩包（ZIP 内包含 JSON 元数据与按 <c>imageFilename</c> 通配模式命名的图片）；
/// 2. 解压后的主题文件夹（文件夹根目录包含 <c>theme.json</c> 或根级 JSON 元数据与图片，兼容 WinDynamicDesktop 本地主题目录）。
/// </summary>
public static class DdwThemeParser
{
    public static DdwTheme Parse(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("DDW 主题路径不能为空。", nameof(sourcePath));
        }

        if (Directory.Exists(sourcePath))
        {
            return ParseDirectory(sourcePath);
        }

        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("DDW 文件不存在。", sourcePath);
        }

        using var archive = ZipFile.OpenRead(sourcePath);
        var metadataEntry = FindArchiveMetadataEntry(archive)
            ?? throw new InvalidDataException("DDW 文件缺少 JSON 元数据。");
        using var stream = metadataEntry.Open();
        using var document = JsonDocument.Parse(stream);
        return BuildTheme(
            document.RootElement,
            metadataEntry.FullName,
            Path.GetFileNameWithoutExtension(sourcePath),
            expectedName => ResolveArchiveEntryName(archive, expectedName));
    }

    /// <summary>把主题内的指定图片条目解压 / 复制到目标路径（先写临时文件再替换，避免半成品文件）。</summary>
    public static void ExtractEntry(string sourcePath, string entryName, string destinationPath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(entryName) || string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("提取参数不能为空。");
        }

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = destinationPath + ".tmp";
        if (Directory.Exists(sourcePath))
        {
            var sourceFile = ResolveDirectoryEntryPath(sourcePath, entryName)
                ?? throw new InvalidDataException($"DDW 主题文件夹缺少图片：{entryName}");
            File.Copy(sourceFile, tempPath, overwrite: true);
            File.Move(tempPath, destinationPath, overwrite: true);
            return;
        }

        using var archive = ZipFile.OpenRead(sourcePath);
        var entry = archive.Entries.FirstOrDefault(item =>
                        string.Equals(item.FullName, entryName, StringComparison.OrdinalIgnoreCase))
                    ?? archive.Entries.FirstOrDefault(item =>
                        string.Equals(item.Name, entryName, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            throw new InvalidDataException($"DDW 文件缺少图片：{entryName}");
        }

        entry.ExtractToFile(tempPath, overwrite: true);
        File.Move(tempPath, destinationPath, overwrite: true);
    }

    private static DdwTheme ParseDirectory(string directoryPath)
    {
        var metadataFile = FindDirectoryMetadataFile(directoryPath)
            ?? throw new InvalidDataException("DDW 主题文件夹缺少 JSON 元数据（theme.json）。");
        using var stream = File.OpenRead(metadataFile);
        using var document = JsonDocument.Parse(stream);
        var fallbackName = new DirectoryInfo(directoryPath).Name;
        return BuildTheme(
            document.RootElement,
            Path.GetFileName(metadataFile),
            fallbackName,
            expectedName => ResolveDirectoryEntryName(directoryPath, expectedName));
    }

    private static DdwTheme BuildTheme(
        JsonElement root,
        string metadataEntryName,
        string fallbackDisplayName,
        Func<string, string?> resolveEntry)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("DDW 元数据格式无效：根节点必须是 JSON 对象。");
        }

        var pattern = ReadString(root, "imageFilename");
        if (string.IsNullOrWhiteSpace(pattern) || !pattern.Contains('*', StringComparison.Ordinal))
        {
            throw new InvalidDataException("DDW 元数据缺少有效的 imageFilename（必须包含 * 通配符）。");
        }

        var displayName = ReadString(root, "displayName");
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = fallbackDisplayName;
        }

        var credits = ReadString(root, "imageCredits") ?? string.Empty;

        string ResolveRequired(string expectedName) =>
            resolveEntry(expectedName)
            ?? throw new InvalidDataException($"DDW 主题缺少图片：{expectedName}");

        IReadOnlyList<DdwImageSlot> ReadSlots(string propertyName)
        {
            if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<DdwImageSlot>();
            }

            var slots = new List<DdwImageSlot>();
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var number))
                {
                    continue;
                }

                var expectedName = pattern.Replace("*", number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
                slots.Add(new DdwImageSlot(number, ResolveRequired(expectedName)));
            }

            return slots;
        }

        var sunrise = ReadSlots("sunriseImageList");
        var day = ReadSlots("dayImageList");
        var sunset = ReadSlots("sunsetImageList");
        var night = ReadSlots("nightImageList");
        if (sunrise.Count == 0 && day.Count == 0 && sunset.Count == 0 && night.Count == 0)
        {
            throw new InvalidDataException("DDW 主题未包含任何时段的图片列表。");
        }

        return new DdwTheme
        {
            DisplayName = displayName.Trim(),
            ImageCredits = credits.Trim(),
            ImageFilenamePattern = pattern,
            MetadataEntryName = metadataEntryName,
            SunriseImages = sunrise,
            DayImages = day,
            SunsetImages = sunset,
            NightImages = night
        };
    }

    private static string? ResolveArchiveEntryName(ZipArchive archive, string expectedName)
    {
        var exact = archive.Entries.FirstOrDefault(entry =>
            string.Equals(entry.FullName, expectedName, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact.FullName;
        }

        // 兜底：按 ZIP 条目文件名匹配（兼容带目录前缀的压缩包）
        return archive.Entries.FirstOrDefault(entry =>
            string.Equals(entry.Name, expectedName, StringComparison.OrdinalIgnoreCase))?.FullName;
    }

    private static string? ResolveDirectoryEntryName(string directoryPath, string expectedName)
    {
        var resolvedPath = ResolveDirectoryEntryPath(directoryPath, expectedName);
        return resolvedPath is null ? null : Path.GetFileName(resolvedPath);
    }

    private static string? ResolveDirectoryEntryPath(string directoryPath, string entryName)
    {
        var directPath = Path.Combine(directoryPath, entryName);
        if (File.Exists(directPath))
        {
            return directPath;
        }

        // Windows 文件系统大小写不敏感，但为跨平台 / 特殊文件系统保留按文件名忽略大小写匹配
        var expectedFileName = Path.GetFileName(entryName);
        try
        {
            return Directory.EnumerateFiles(directoryPath)
                .FirstOrDefault(path => string.Equals(Path.GetFileName(path), expectedFileName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ZipArchiveEntry? FindArchiveMetadataEntry(ZipArchive archive)
    {
        var jsonEntries = archive.Entries
            .Where(entry => !string.IsNullOrEmpty(entry.Name) &&
                            string.Equals(Path.GetExtension(entry.Name), ".json", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (jsonEntries.Count == 0)
        {
            return null;
        }

        // 优先根目录的 theme.json，其次任意根目录 .json，最后任意 .json
        var rootEntries = jsonEntries
            .Where(entry => !entry.FullName.Contains('/', StringComparison.Ordinal) &&
                            !entry.FullName.Contains('\\', StringComparison.Ordinal))
            .ToList();
        return rootEntries.FirstOrDefault(entry => string.Equals(entry.Name, "theme.json", StringComparison.OrdinalIgnoreCase))
               ?? rootEntries.FirstOrDefault()
               ?? jsonEntries[0];
    }

    private static string? FindDirectoryMetadataFile(string directoryPath)
    {
        var themeJson = Path.Combine(directoryPath, "theme.json");
        if (File.Exists(themeJson))
        {
            return themeJson;
        }

        try
        {
            return Directory.EnumerateFiles(directoryPath, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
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
