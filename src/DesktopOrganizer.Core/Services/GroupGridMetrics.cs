namespace DesktopOrganizer.Core.Services;

/// <summary>分组网格与面板布局常量（初版基线，见接口与数据设计 6.3）。</summary>
public static class GroupGridMetrics
{
    public const int TitleBarHeight = 36;

    public const int ContentPadding = 12;

    public const int IconCellWidth = 88;

    public const int IconCellHeight = 96;

    public const int MinGroupWidth = IconCellWidth + 2 * ContentPadding;

    public const int MinGroupHeight = TitleBarHeight + IconCellHeight + 2 * ContentPadding;

    public const int DefaultGroupWidth = 320;

    public const int DefaultGroupHeight = 360;
}
