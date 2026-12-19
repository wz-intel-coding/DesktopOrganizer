using DesktopOrganizer.Widgets.Clock;

namespace Widgets.Tests;

public sealed class ClockFormatterTests
{
    [Fact]
    public void FormatTime_Supports24And12Hour()
    {
        var afternoon = new DateTime(2024, 12, 19, 13, 5, 9);
        Assert.Equal("13:05:09", ClockFormatter.FormatTime(afternoon, use24Hour: true));
        Assert.Equal("1:05:09", ClockFormatter.FormatTime(afternoon, use24Hour: false));

        var midnight = new DateTime(2024, 12, 19, 0, 5, 9);
        Assert.Equal("00:05:09", ClockFormatter.FormatTime(midnight, use24Hour: true));
        Assert.Equal("12:05:09", ClockFormatter.FormatTime(midnight, use24Hour: false));

        var noon = new DateTime(2024, 12, 19, 12, 5, 9);
        Assert.Equal("12:05:09", ClockFormatter.FormatTime(noon, use24Hour: false));
    }

    [Fact]
    public void FormatDateAndWeekday_UsesChinesePresentation()
    {
        var date = new DateTime(2024, 12, 19);
        Assert.Equal("2024年12月19日", ClockFormatter.FormatDate(date));
        Assert.Equal("星期四", ClockFormatter.FormatWeekday(date));
    }

    [Fact]
    public void FormatSubLine_RespectsDateAndWeekdayToggles()
    {
        var date = new DateTime(2024, 12, 19);
        Assert.Equal("2024年12月19日 星期四", ClockFormatter.FormatSubLine(date, showDate: true, showWeekday: true));
        Assert.Equal("2024年12月19日", ClockFormatter.FormatSubLine(date, showDate: true, showWeekday: false));
        Assert.Equal("星期四", ClockFormatter.FormatSubLine(date, showDate: false, showWeekday: true));
        Assert.Equal(string.Empty, ClockFormatter.FormatSubLine(date, showDate: false, showWeekday: false));
    }

    [Fact]
    public void GetAnalogAngles_CalculatesHourMinuteSecondDegrees()
    {
        var (hour, minute, second) = ClockFormatter.GetAnalogAngles(new DateTime(2024, 1, 1, 3, 0, 0));
        Assert.Equal(90, hour, 3);
        Assert.Equal(0, minute, 3);
        Assert.Equal(0, second, 3);

        var (hour2, minute2, second2) = ClockFormatter.GetAnalogAngles(new DateTime(2024, 1, 1, 0, 30, 0));
        Assert.Equal(15, hour2, 3);
        Assert.Equal(180, minute2, 3);
        Assert.Equal(0, second2, 3);
    }
}
