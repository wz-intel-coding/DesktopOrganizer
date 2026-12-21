using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace Desktop.Tests;

public sealed class GroupAutoFitLayoutTests
{
    [Fact]
    public void FindBounds_GrowsAndShiftsPanel_WhenDefaultPanelCannotFitAllIconsAtHighDpi()
    {
        // 复现 Win10 虚拟机 125% DPI 场景：面板内容区按 93×127 原生单元格只能排下 3×2=6 个图标，
        // 9 个应用图标需要自动扩展并避开右侧与下方已有分组。
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 2560, 1360),
            new PixelRect(0, 0, 2560, 1330),
            1.25,
            true);
        var current = new PixelRect(1290, 30, 400, 450);
        var others = new List<PixelRect>
        {
            new(1290, 500, 400, 450),
            new(1710, 30, 400, 450),
            new(1710, 500, 400, 450),
            new(2130, 30, 400, 450),
            new(2130, 500, 400, 450)
        };

        var result = GroupAutoFitLayout.FindBounds(
            monitor,
            current,
            others,
            3,
            0,
            93,
            127,
            new HashSet<(int X, int Y)>(),
            9);

        Assert.NotNull(result);
        var bounds = result.Value;
        Assert.True(bounds.Width >= current.Width);
        Assert.True(bounds.Height >= current.Height);
        Assert.InRange(bounds.X, 0, 2560 - bounds.Width);
        Assert.InRange(bounds.Y, 0, 1330 - bounds.Height);
        Assert.DoesNotContain(others, other => Intersects(bounds, other));
        Assert.True(Math.Abs(bounds.X - current.X) + Math.Abs(bounds.Y - current.Y) < 200);
        Assert.True(CountFreeSlots(bounds, 45, 15, 3, 0, 93, 127, new HashSet<(int X, int Y)>()) >= 9);
    }

    [Fact]
    public void FindBounds_KeepsPositionAndGrowsInPlace_WhenSpaceIsAvailable()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            1.0,
            true);
        var current = new PixelRect(100, 100, 320, 360);

        var result = GroupAutoFitLayout.FindBounds(
            monitor,
            current,
            Array.Empty<PixelRect>(),
            0,
            0,
            88,
            96,
            new HashSet<(int X, int Y)>(),
            12);

        Assert.NotNull(result);
        var bounds = result.Value;
        Assert.Equal(100, bounds.X);
        Assert.Equal(100, bounds.Y);
        Assert.True(bounds.Width >= 320);
        Assert.True(bounds.Height >= 360);
        Assert.True(CountFreeSlots(bounds, 36, 12, 0, 0, 88, 96, new HashSet<(int X, int Y)>()) >= 12);
    }

    [Fact]
    public void FindBounds_AvoidsOtherGroupsAndOccupiedSlots()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 800, 600),
            new PixelRect(0, 0, 800, 560),
            1.0,
            true);
        var current = new PixelRect(300, 100, 320, 360);
        var others = new List<PixelRect> { new(620, 100, 160, 360) };
        // 当前面板 2×2 槽位：占据左上角两个槽位后只剩 2 个可用槽位
        var occupied = new HashSet<(int X, int Y)> { (352, 192), (440, 192) };

        var result = GroupAutoFitLayout.FindBounds(
            monitor,
            current,
            others,
            0,
            0,
            88,
            96,
            occupied,
            8);

        Assert.NotNull(result);
        var bounds = result.Value;
        Assert.InRange(bounds.X, 0, 800 - bounds.Width);
        Assert.InRange(bounds.Y, 0, 560 - bounds.Height);
        Assert.DoesNotContain(others, other => Intersects(bounds, other));
        Assert.True(CountFreeSlots(bounds, 36, 12, 0, 0, 88, 96, occupied) >= 8);
    }

    [Fact]
    public void FindBounds_AvoidOccupiedArea_SkipsPlacementOverExistingIcons()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            1.0,
            true);
        var occupied = new HashSet<(int X, int Y)>();
        for (int row = 0; row < 7; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                occupied.Add((35 + column * 115, 2 + row * 117));
            }
        }

        var result = GroupAutoFitLayout.FindBounds(
            monitor,
            new PixelRect(100, 100, 320, 360),
            Array.Empty<PixelRect>(),
            35,
            2,
            115,
            117,
            occupied,
            2,
            avoidOccupiedArea: true);

        Assert.NotNull(result);
        var bounds = result.Value;
        Assert.DoesNotContain(
            occupied,
            slot => Intersects(bounds, new PixelRect(slot.X, slot.Y, 115, 117)));
        Assert.True(CountFreeSlots(bounds, 36, 12, 35, 2, 115, 117, occupied) >= 2);
    }

    [Fact]
    public void FindBounds_ReturnsNull_WhenWorkAreaCannotFitRequiredSlots()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 300, 200),
            new PixelRect(0, 0, 300, 160),
            1.0,
            true);

        var result = GroupAutoFitLayout.FindBounds(
            monitor,
            new PixelRect(0, 0, 140, 195),
            Array.Empty<PixelRect>(),
            0,
            0,
            115,
            117,
            new HashSet<(int X, int Y)>(),
            10);

        Assert.Null(result);
    }

    private static int CountFreeSlots(
        PixelRect bounds,
        int titleHeight,
        int padding,
        int latticeOriginX,
        int latticeOriginY,
        int cellWidth,
        int cellHeight,
        IReadOnlySet<(int X, int Y)> occupied)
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

                if (!occupied.Contains((x, y)))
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
