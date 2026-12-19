using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>
/// M3.3 / D-9 折叠图标自由区落点计算（纯函数）：
/// 在所属显示器工作区内按原生图标晶格寻找空闲槽位，排除其他图标已占用槽位与分组面板区域；
/// 冲突时优先保留用户已有位置（不覆盖任何已占用槽位）。
/// </summary>
public static class DesktopFreeSlotFinder
{
    /// <summary>计算自由区可用槽位（按从左到右、从上到下顺序返回相对显示器左上角的物理像素坐标）。</summary>
    public static IReadOnlyList<PixelPoint> FindSlots(
        MonitorDescriptor monitor,
        int latticeOriginX,
        int latticeOriginY,
        int cellWidth,
        int cellHeight,
        IReadOnlySet<(int X, int Y)> occupiedSlots,
        IReadOnlyList<PixelRect> excludedRects,
        int count)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(occupiedSlots);
        ArgumentNullException.ThrowIfNull(excludedRects);
        if (count <= 0)
        {
            return Array.Empty<PixelPoint>();
        }

        if (cellWidth <= 0 || cellHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cellWidth), "图标单元格尺寸必须大于 0。");
        }

        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workRight = workLeft + monitor.WorkArea.Width;
        var workBottom = workTop + monitor.WorkArea.Height;

        var firstColumn = (int)Math.Ceiling((workLeft - latticeOriginX) / (double)cellWidth);
        var lastColumn = (int)Math.Floor((workRight - cellWidth - latticeOriginX) / (double)cellWidth);
        var firstRow = (int)Math.Ceiling((workTop - latticeOriginY) / (double)cellHeight);
        var lastRow = (int)Math.Floor((workBottom - cellHeight - latticeOriginY) / (double)cellHeight);
        if (lastColumn < firstColumn || lastRow < firstRow)
        {
            return Array.Empty<PixelPoint>();
        }

        var slots = new List<PixelPoint>(Math.Min(count, 32));
        for (int row = firstRow; row <= lastRow && slots.Count < count; row++)
        {
            for (int column = firstColumn; column <= lastColumn && slots.Count < count; column++)
            {
                var x = latticeOriginX + column * cellWidth;
                var y = latticeOriginY + row * cellHeight;
                if (occupiedSlots.Contains((x, y)))
                {
                    continue;
                }

                var candidate = new PixelRect(x, y, cellWidth, cellHeight);
                if (excludedRects.Any(rect => Intersects(candidate, rect)))
                {
                    continue;
                }

                slots.Add(new PixelPoint(x, y));
            }
        }

        return slots;
    }

    private static bool Intersects(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width &&
        a.X + a.Width > b.X &&
        a.Y < b.Y + b.Height &&
        a.Y + a.Height > b.Y;
}
