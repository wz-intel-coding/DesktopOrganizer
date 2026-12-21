namespace DesktopOrganizer.Wallpapers.Ddw;

/// <summary>DDW 主题中单个时段图片槽位：Number 为 JSON 列表里的图片序号，EntryName 为 ZIP 内实际条目名。</summary>
public sealed record DdwImageSlot(int Number, string EntryName);

/// <summary>解析后的 DDW（WinDynamicDesktop 动态壁纸主题）元数据。</summary>
public sealed class DdwTheme
{
    public string DisplayName { get; init; } = string.Empty;

    public string ImageCredits { get; init; } = string.Empty;

    /// <summary>图片文件名通配模式，例如 <c>24hr-BigSur-1_*.jpeg</c>。</summary>
    public string ImageFilenamePattern { get; init; } = string.Empty;

    public string MetadataEntryName { get; init; } = string.Empty;

    public IReadOnlyList<DdwImageSlot> SunriseImages { get; init; } = Array.Empty<DdwImageSlot>();

    public IReadOnlyList<DdwImageSlot> DayImages { get; init; } = Array.Empty<DdwImageSlot>();

    public IReadOnlyList<DdwImageSlot> SunsetImages { get; init; } = Array.Empty<DdwImageSlot>();

    public IReadOnlyList<DdwImageSlot> NightImages { get; init; } = Array.Empty<DdwImageSlot>();
}
