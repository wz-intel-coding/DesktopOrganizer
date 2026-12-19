using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>分组内图标的网格排布与排序规则（纯函数，见接口与数据设计 6.2 / 6.3）。</summary>
public static class GroupIconGridLayout
{
    /// <summary>计算分组内容区可容纳的列数（至少 1 列）。</summary>
    public static int CalculateColumns(int groupWidth)
    {
        var usableWidth = groupWidth - 2 * GroupGridMetrics.ContentPadding;
        if (usableWidth < GroupGridMetrics.IconCellWidth)
        {
            return 1;
        }

        return Math.Max(1, usableWidth / GroupGridMetrics.IconCellWidth);
    }

    /// <summary>按 SortOrder 索引计算图标单元格左上角相对所属显示器的物理像素坐标。</summary>
    public static PixelPoint GetCellPosition(int groupX, int groupY, int groupWidth, int index)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index), "图标索引不能为负数。");
        }

        var columns = CalculateColumns(groupWidth);
        var row = index / columns;
        var column = index % columns;
        return new PixelPoint(
            groupX + GroupGridMetrics.ContentPadding + column * GroupGridMetrics.IconCellWidth,
            groupY + GroupGridMetrics.TitleBarHeight + GroupGridMetrics.ContentPadding + row * GroupGridMetrics.IconCellHeight);
    }

    public static PixelPoint GetCellPosition(DesktopGroup group, int index)
    {
        ArgumentNullException.ThrowIfNull(group);
        return GetCellPosition(group.X, group.Y, group.Width, index);
    }

    /// <summary>
    /// 按图标位置「从上到下、从左到右」排序（Y 升序，Y 相同按 X 升序，再按路径稳定排序），返回排序后的文件路径。
    /// </summary>
    public static IReadOnlyList<string> SortPathsByPosition(IEnumerable<(string FilePath, int X, int Y)> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items
            .OrderBy(item => item.Y)
            .ThenBy(item => item.X)
            .ThenBy(item => item.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(item => item.FilePath)
            .ToList();
    }
}
