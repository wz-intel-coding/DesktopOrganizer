using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace DesktopOrganizer.Wallpapers.Ddw;

/// <summary>
/// M6.1 DDW 文件解析器：.ddw 是 ZIP 压缩包，包含一个 JSON 元数据（theme.json 或与主题同名 .json）
/// 以及按 <c>imageFilename</c> 通配模式命名的多张图片。
/// </summary>
public static class DdwThemeParser
{
    public static DdwTheme Parse(string ddwPath)
    {
        if (string.IsNullOrWhiteSpace(ddwPath))
        {
            throw new ArgumentException("DDW 文件路径不能为空。", nameof(ddwPath));
        }

        if (!File.Exists(ddwPath))
        {
            throw new FileNotFoundException("DDW 文件不存在。", ddwPath);
        }

        using var archive = ZipFile.OpenRead(ddwPath);
        var metadataEntry = FindMetadataEntry(archive)
            ?? throw new InvalidDataException("DDW 文件缺少 JSON 元数据。");

        using var stream = metadataEntry.Open();
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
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
            displayName = Path.GetFileNameWithoutExtension(ddwPath);
        }

        var credits = ReadString(root, "imageCredits") ?? string.Empty;
        var entryNames = archive.Entries.ToDictionary(entry => entry.FullName, StringComparer.OrdinalIgnoreCase);

        string ResolveEntryName(int number)
        {
            var expectedName = pattern.Replace("*", number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            if (entryNames.ContainsKey(expectedName))
            {
                return expectedName;
            }

            // 兜底：按 ZIP 条目文件名匹配（兼容带目录前缀的压缩包）
            var matched = archive.Entries.FirstOrDefault(entry =>
                string.Equals(entry.Name, expectedName, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                return matched.FullName;
            }

            throw new InvalidDataException($"DDW 文件缺少图片：{expectedName}");
        }

        var sunrise = ReadSlots(root, "sunriseImageList", ResolveEntryName);
        var day = ReadSlots(root, "dayImageList", ResolveEntryName);
        var sunset = ReadSlots(root, "sunsetImageList", ResolveEntryName);
        var night = ReadSlots(root, "nightImageList", ResolveEntryName);
        if (sunrise.Count == 0 && day.Count == 0 && sunset.Count == 0 && night.Count == 0)
        {
            throw new InvalidDataException("DDW 主题未包含任何时段的图片列表。");
        }

        return new DdwTheme
        {
            DisplayName = displayName.Trim(),
            ImageCredits = credits.Trim(),
            ImageFilenamePattern = pattern,
            MetadataEntryName = metadataEntry.FullName,
            SunriseImages = sunrise,
            DayImages = day,
            SunsetImages = sunset,
            NightImages = night
        };
    }

    /// <summary>把 ZIP 内指定图片条目解压到目标路径（先写临时文件再替换，避免半成品文件）。</summary>
    public static void ExtractEntry(string ddwPath, string entryName, string destinationPath)
    {
        if (string.IsNullOrWhiteSpace(ddwPath) || string.IsNullOrWhiteSpace(entryName) || string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("提取参数不能为空。");
        }

        using var archive = ZipFile.OpenRead(ddwPath);
        var entry = archive.Entries.FirstOrDefault(item =>
                        string.Equals(item.FullName, entryName, StringComparison.OrdinalIgnoreCase))
                    ?? archive.Entries.FirstOrDefault(item =>
                        string.Equals(item.Name, entryName, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            throw new InvalidDataException($"DDW 文件缺少图片：{entryName}");
        }

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = destinationPath + ".tmp";
        entry.ExtractToFile(tempPath, overwrite: true);
        File.Move(tempPath, destinationPath, overwrite: true);
    }

    private static ZipArchiveEntry? FindMetadataEntry(ZipArchive archive)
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

    private static string? ReadString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static IReadOnlyList<DdwImageSlot> ReadSlots(
        JsonElement root,
        string propertyName,
        Func<int, string> resolveEntryName)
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

            slots.Add(new DdwImageSlot(number, resolveEntryName(number)));
        }

        return slots;
    }
}
