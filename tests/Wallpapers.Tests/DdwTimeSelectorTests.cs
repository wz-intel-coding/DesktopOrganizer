using DesktopOrganizer.Wallpapers.Ddw;

namespace Wallpapers.Tests;

public sealed class DdwTimeSelectorTests
{
    private static readonly DdwTheme Theme = new()
    {
        DisplayName = "Test",
        SunriseImages = [Slot(2), Slot(3), Slot(4)],
        DayImages = [Slot(5), Slot(6), Slot(7), Slot(8), Slot(9)],
        SunsetImages = [Slot(10), Slot(11), Slot(12), Slot(13)],
        NightImages = [Slot(14), Slot(15), Slot(16), Slot(1)]
    };

    [Theory]
    [InlineData(5, 59, DdwTimePeriod.Night, 1, 3, 6, 0)]
    [InlineData(6, 0, DdwTimePeriod.Sunrise, 2, 0, 7, 0)]
    [InlineData(8, 59, DdwTimePeriod.Sunrise, 4, 2, 9, 0)]
    [InlineData(9, 0, DdwTimePeriod.Day, 5, 0, 10, 36)]
    [InlineData(16, 59, DdwTimePeriod.Day, 9, 4, 17, 0)]
    [InlineData(17, 0, DdwTimePeriod.Sunset, 10, 0, 17, 30)]
    [InlineData(18, 59, DdwTimePeriod.Sunset, 13, 3, 19, 0)]
    [InlineData(19, 0, DdwTimePeriod.Night, 14, 0, 21, 45)]
    [InlineData(0, 0, DdwTimePeriod.Night, 15, 1, 0, 30)]
    [InlineData(3, 15, DdwTimePeriod.Night, 1, 3, 6, 0)]
    public void Select_UsesFixedLocalTimeWindows(
        int hour,
        int minute,
        DdwTimePeriod expectedPeriod,
        int expectedImageNumber,
        int expectedSlotIndex,
        int expectedNextHour,
        int expectedNextMinute)
    {
        var now = new DateTime(2026, 12, 21, hour, minute, 0);

        var selection = DdwTimeSelector.Select(Theme, now);

        Assert.Equal(expectedPeriod, selection.Period);
        Assert.Equal(expectedImageNumber, selection.ImageNumber);
        Assert.Equal(expectedSlotIndex, selection.SlotIndex);
        Assert.Equal(selection.SlotCount, selection.SlotCount);
        Assert.Equal(
            new DateTime(2026, 12, 21, expectedNextHour, expectedNextMinute, 0),
            selection.NextTransitionLocal);
        Assert.Equal($"wall_{expectedImageNumber}.jpeg", selection.EntryName);
    }

    [Fact]
    public void Select_FallsBackToOtherNonEmptyList_WhenPeriodListIsEmpty()
    {
        var theme = new DdwTheme
        {
            DisplayName = "Fallback",
            SunriseImages = Array.Empty<DdwImageSlot>(),
            DayImages = [Slot(3), Slot(4)],
            SunsetImages = Array.Empty<DdwImageSlot>(),
            NightImages = Array.Empty<DdwImageSlot>()
        };

        var selection = DdwTimeSelector.Select(theme, new DateTime(2026, 12, 21, 6, 30, 0));

        Assert.Equal(DdwTimePeriod.Sunrise, selection.Period);
        Assert.Equal(3, selection.ImageNumber);
        Assert.Equal(2, selection.SlotCount);
    }

    private static DdwImageSlot Slot(int number) => new(number, $"wall_{number}.jpeg");
}
