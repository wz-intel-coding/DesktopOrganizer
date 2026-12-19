using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace Desktop.Tests;

public sealed class DesktopFreeSlotFinderTests
{
    private static readonly MonitorDescriptor Monitor = new(
        @"\\.\DISPLAY1",
        new PixelRect(0, 0, 1000, 800),
        new PixelRect(0, 0, 1000, 760),
        1.0,
        true);

    [Fact]
    public void FindSlots_SkipsOccupiedSlotsAndExcludedRects()
    {
        var occupied = new HashSet<(int X, int Y)> { (25, 10) };
        var excluded = new List<PixelRect> { new(140, 10, 400, 200) };

        var slots = DesktopFreeSlotFinder.FindSlots(Monitor, 25, 10, 115, 117, occupied, excluded, 3);

        // 25 被占用；140/255/370/485 与排除区域相交；其后为空槽
        Assert.Equal(
            [new PixelPoint(600, 10), new PixelPoint(715, 10), new PixelPoint(830, 10)],
            slots);
    }

    [Fact]
    public void FindSlots_OnlyReturnsSlotsFullyInsideWorkArea()
    {
        // 工作区高度 760：y + 117 <= 760 → 10, 127, 244, 361, 478, 595（712+117=829 超出）
        var slots = DesktopFreeSlotFinder.FindSlots(
            Monitor,
            25,
            10,
            115,
            117,
            new HashSet<(int X, int Y)>(),
            Array.Empty<PixelRect>(),
            100);

        Assert.All(slots, slot => Assert.True(slot.Y + 117 <= 760));
        Assert.All(slots, slot => Assert.True(slot.X >= 0 && slot.X + 115 <= 1000));
        Assert.Contains(new PixelPoint(25, 10), slots);
        Assert.Contains(new PixelPoint(830, 10), slots);
        Assert.DoesNotContain(slots, slot => slot.Y != 2 && slot.Y + 117 > 760);
        Assert.DoesNotContain(slots, slot => slot.Y >= 712);
    }

    [Fact]
    public void FindSlots_RespectsRequestedCount_AndZeroOrEmptyCases()
    {
        Assert.Empty(DesktopFreeSlotFinder.FindSlots(
            Monitor, 25, 10, 115, 117, new HashSet<(int X, int Y)>(), Array.Empty<PixelRect>(), 0));
        Assert.Empty(DesktopFreeSlotFinder.FindSlots(
            Monitor,
            0,
            0,
            1000,
            800,
            new HashSet<(int X, int Y)>(),
            Array.Empty<PixelRect>(),
            1));

        var slots = DesktopFreeSlotFinder.FindSlots(
            Monitor, 25, 10, 115, 117, new HashSet<(int X, int Y)>(), Array.Empty<PixelRect>(), 2);
        Assert.Equal([new PixelPoint(25, 10), new PixelPoint(140, 10)], slots);
    }
}
