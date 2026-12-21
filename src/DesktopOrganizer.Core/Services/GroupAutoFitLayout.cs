using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>
/// 分组面板自动扩展布局（纯函数）：
/// 当分组内容区的可用网格槽位不足以容纳全部组内图标时，计算一个位于显示器工作区内、
/// 不与其他分组重叠且能提供足够槽位的新面板边界；优先保持原位置与尺寸（仅按需扩展），
/// 其次最小化位移与面积增长。无可行解时返回 null，由调用方按原尺寸尽力排布并记录告警。
/// </summary>
public static class GroupAutoFitLayout
{
    /// <summary>计算可容纳 <paramref name="requiredSlots"/> 个图标的分组面板边界（相对所属显示器左上角的物理像素）。</summary>
    /// <param name="avoidOccupiedArea">
    /// 为 true 时要求整个面板区域不与任何已占用图标单元格相交（用于显示器断开后迁移分组，避免面板盖住其它桌面图标）；
    /// 为 false 时仅要求分组内容区内有足够的空槽位。
    /// </param>
    public static PixelRect? FindBounds(
        MonitorDescriptor monitor,
        PixelRect currentBounds,
        IReadOnlyList<PixelRect> otherGroupRects,
        int latticeOriginX,
        int latticeOriginY,
        int cellWidth,
        int cellHeight,
        IReadOnlySet<(int X, int Y)> occupiedSlots,
        int requiredSlots,
        bool avoidOccupiedArea = false)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(otherGroupRects);
        ArgumentNullException.ThrowIfNull(occupiedSlots);
        if (requiredSlots <= 0 || cellWidth <= 0 || cellHeight <= 0)
        {
            return null;
        }

        var dpiScale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
        var titleHeight = (int)Math.Round(GroupGridMetrics.TitleBarHeight * dpiScale);
        var padding = (int)Math.Round(GroupGridMetrics.ContentPadding * dpiScale);
        var minWidth = Math.Max(1, (int)Math.Round(GroupGridMetrics.MinGroupWidth * dpiScale));
        var minHeight = Math.Max(1, (int)Math.Round(GroupGridMetrics.MinGroupHeight * dpiScale));
        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workWidth = Math.Max(1, monitor.WorkArea.Width);
        var workHeight = Math.Max(1, monitor.WorkArea.Height);
        var workRight = workLeft + workWidth;
        var workBottom = workTop + workHeight;

        var maxColumns = Math.Max(1, (workWidth - 2 * padding) / cellWidth);
        var maxRows = Math.Max(1, (workHeight - titleHeight - 2 * padding) / cellHeight);
        var maxColumnsToTry = Math.Min(maxColumns, requiredSlots);
        var maxRowsToTry = Math.Min(maxRows, requiredSlots);

        // 候选位置：当前坐标、工作区左上角、以及内容区起点恰好对齐原生图标晶格的位置
        var xCandidates = new SortedSet<int> { currentBounds.X, workLeft };
        var firstColumnIndex = (int)Math.Ceiling((workLeft + padding - latticeOriginX) / (double)cellWidth);
        var lastColumnIndex = (int)Math.Floor((workRight - minWidth + padding - latticeOriginX) / (double)cellWidth);
        for (int k = firstColumnIndex; k <= lastColumnIndex; k++)
        {
            var x = latticeOriginX + k * cellWidth - padding;
            if (x >= workLeft && x + minWidth <= workRight)
            {
                xCandidates.Add(x);
            }
        }

        var yCandidates = new SortedSet<int> { currentBounds.Y, workTop };
        var firstRowIndex = (int)Math.Ceiling((workTop + titleHeight + padding - latticeOriginY) / (double)cellHeight);
        var lastRowIndex = (int)Math.Floor((workBottom - minHeight + titleHeight + padding - latticeOriginY) / (double)cellHeight);
        for (int m = firstRowIndex; m <= lastRowIndex; m++)
        {
            var y = latticeOriginY + m * cellHeight - titleHeight - padding;
            if (y >= workTop && y + minHeight <= workBottom)
            {
                yCandidates.Add(y);
            }
        }

        var orderedXs = xCandidates.OrderBy(x => Math.Abs(x - currentBounds.X)).ToList();
        var orderedYs = yCandidates.OrderBy(y => Math.Abs(y - currentBounds.Y)).ToList();

        PixelRect? best = null;
        var bestDisplacement = long.MaxValue;
        var bestArea = long.MaxValue;
        var bestSizeDelta = long.MaxValue;

        for (int columns = 1; columns <= maxColumnsToTry; columns++)
        {
            var minRows = (requiredSlots + columns - 1) / columns;
            if (minRows > maxRowsToTry)
            {
                continue;
            }

            for (int rows = minRows; rows <= maxRowsToTry; rows++)
            {
                foreach (var x in orderedXs)
                {
                    var displacementX = Math.Abs(x - currentBounds.X);
                    if (displacementX > bestDisplacement)
                    {
                        continue;
                    }

                    var baseX = latticeOriginX + (int)Math.Ceiling((x + padding - latticeOriginX) / (double)cellWidth) * cellWidth;
                    var neededWidth = baseX + columns * cellWidth - 1 + padding - x;
                    var width = Math.Max(Math.Max(currentBounds.Width, minWidth), neededWidth);
                    if (width > workWidth || x + width > workRight)
                    {
                        continue;
                    }

                    foreach (var y in orderedYs)
                    {
                        var displacement = displacementX + Math.Abs(y - currentBounds.Y);
                        if (displacement > bestDisplacement)
                        {
                            continue;
                        }

                        var baseY = latticeOriginY + (int)Math.Ceiling((y + titleHeight + padding - latticeOriginY) / (double)cellHeight) * cellHeight;
                        var neededHeight = baseY + rows * cellHeight - 1 + padding - y;
                        var height = Math.Max(Math.Max(currentBounds.Height, minHeight), neededHeight);
                        if (height > workHeight || y + height > workBottom)
                        {
                            continue;
                        }

                        var candidate = new PixelRect(x, y, width, height);
                        if (otherGroupRects.Any(rect => Intersects(candidate, rect)))
                        {
                            continue;
                        }

                        if (avoidOccupiedArea &&
                            occupiedSlots.Any(slot => Intersects(candidate, new PixelRect(slot.X, slot.Y, cellWidth, cellHeight))))
                        {
                            continue;
                        }

                        var area = (long)width * height;
                        var sizeDelta = Math.Abs(width - currentBounds.Width) + Math.Abs(height - currentBounds.Height);
                        if (displacement == bestDisplacement &&
                            (area > bestArea || (area == bestArea && sizeDelta >= bestSizeDelta)))
                        {
                            continue;
                        }

                        if (CountFreeSlots(candidate, titleHeight, padding, latticeOriginX, latticeOriginY, cellWidth, cellHeight, occupiedSlots) < requiredSlots)
                        {
                            continue;
                        }

                        best = candidate;
                        bestDisplacement = displacement;
                        bestArea = area;
                        bestSizeDelta = sizeDelta;
                    }
                }
            }
        }

        return best;
    }

    private static int CountFreeSlots(
        PixelRect bounds,
        int titleHeight,
        int padding,
        int latticeOriginX,
        int latticeOriginY,
        int cellWidth,
        int cellHeight,
        IReadOnlySet<(int X, int Y)> occupiedSlots)
    {
        var contentLeft = bounds.X + padding;
        var contentTop = bounds.Y + titleHeight + padding;
        var contentRight = bounds.X + bounds.Width - padding;
        var contentBottom = bounds.Y + bounds.Height - padding;
        var baseX = latticeOriginX + (int)Math.Ceiling((contentLeft - latticeOriginX) / (double)cellWidth) * cellWidth;
        var baseY = latticeOriginY + (int)Math.Ceiling((contentTop - latticeOriginY) / (double)cellHeight) * cellHeight;
        var columns = Math.Max(1, (contentRight - baseX + 1) / cellWidth);
        var rows = Math.Max(1, (contentBottom - baseY + 1) / cellHeight);

        var free = 0;
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                var x = baseX + column * cellWidth;
                var y = baseY + row * cellHeight;
                if (x + cellWidth > contentRight + cellWidth / 2 || y + cellHeight > contentBottom + cellHeight / 2)
                {
                    continue;
                }

                if (!occupiedSlots.Contains((x, y)))
                {
                    free++;
                }
            }
        }

        return free;
    }

    private static bool Intersects(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width &&
        a.X + a.Width > b.X &&
        a.Y < b.Y + b.Height &&
        a.Y + a.Height > b.Y;
}
