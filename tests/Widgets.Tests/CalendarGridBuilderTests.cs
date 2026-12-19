using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Calendar;

namespace Widgets.Tests;

public sealed class CalendarGridBuilderTests
{
    [Fact]
    public void BuildMonth_MondayStart_February2024LeapYear_HighlightsTodayAndSelected()
    {
        var today = new DateTime(2024, 2, 15);
        var selected = new DateTime(2024, 2, 10);

        var cells = CalendarGridBuilder.BuildMonth(2024, 2, WeekStartDay.Monday, today, selected);

        Assert.Equal(42, cells.Count);
        // 2024-02-01 是周四；周一起始时前面有 3 个占位格（周一 / 周二 / 周三）
        Assert.Null(cells[0].Date);
        Assert.Null(cells[1].Date);
        Assert.Null(cells[2].Date);
        Assert.Equal(new DateTime(2024, 2, 1), cells[3].Date);
        // 闰年 2 月共 29 天：索引 3 + 28 = 31
        Assert.Equal(new DateTime(2024, 2, 29), cells[31].Date);
        Assert.Null(cells[32].Date);
        Assert.True(cells[3 + 14].IsToday);
        Assert.True(cells[3 + 9].IsSelected);
        Assert.False(cells[2 + 14].IsToday);
        Assert.False(cells[3].IsToday);
        Assert.All(cells.Where(cell => cell.Date is null), cell => Assert.False(cell.IsCurrentMonth));
    }

    [Fact]
    public void BuildMonth_SundayStart_ShiftsLeadingBlanks()
    {
        // 2024-09-01 是周日：周日起始在第 0 格；周一起始在第 6 格
        var sundayFirst = CalendarGridBuilder.BuildMonth(2024, 9, WeekStartDay.Sunday, new DateTime(2024, 9, 10), null);
        Assert.Equal(new DateTime(2024, 9, 1), sundayFirst[0].Date);
        Assert.Equal(30, sundayFirst.Count(cell => cell.Date is not null));

        var mondayFirst = CalendarGridBuilder.BuildMonth(2024, 9, WeekStartDay.Monday, new DateTime(2024, 9, 10), null);
        for (int i = 0; i < 6; i++)
        {
            Assert.Null(mondayFirst[i].Date);
        }

        Assert.Equal(new DateTime(2024, 9, 1), mondayFirst[6].Date);
    }

    [Fact]
    public void GetWeekdayHeaders_FollowWeekStartDay()
    {
        Assert.Equal(["一", "二", "三", "四", "五", "六", "日"], CalendarGridBuilder.GetWeekdayHeaders(WeekStartDay.Monday));
        Assert.Equal(["日", "一", "二", "三", "四", "五", "六"], CalendarGridBuilder.GetWeekdayHeaders(WeekStartDay.Sunday));
    }

    [Fact]
    public void MonthNavigation_HandlesYearBoundaries()
    {
        Assert.Equal((2023, 12), CalendarGridBuilder.GetPreviousMonth(2024, 1));
        Assert.Equal((2025, 1), CalendarGridBuilder.GetNextMonth(2024, 12));
        Assert.Equal((2024, 10), CalendarGridBuilder.GetNextMonth(2024, 9));
        Assert.Equal((2024, 8), CalendarGridBuilder.GetPreviousMonth(2024, 9));
    }
}
