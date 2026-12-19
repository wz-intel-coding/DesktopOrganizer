using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Widgets.Calendar;

/// <summary>日历月视图网格单元（Date 为 null 表示相邻月份的占位空白格）。</summary>
public sealed record CalendarDayCell(DateTime? Date, bool IsCurrentMonth, bool IsToday, bool IsSelected);

/// <summary>日历月视图网格生成（纯函数，M4.4 / M4.8）。</summary>
public static class CalendarGridBuilder
{
    /// <summary>将星期映射为列索引（周日 / 周一起始）。</summary>
    public static int GetWeekdayIndex(DayOfWeek dayOfWeek, WeekStartDay weekStartDay)
    {
        var index = (int)dayOfWeek;
        if (weekStartDay == WeekStartDay.Monday)
        {
            return (index + 6) % 7;
        }

        return index;
    }

    public static IReadOnlyList<string> GetWeekdayHeaders(WeekStartDay weekStartDay) =>
        weekStartDay == WeekStartDay.Monday
            ? ["一", "二", "三", "四", "五", "六", "日"]
            : ["日", "一", "二", "三", "四", "五", "六"];

    /// <summary>生成指定年月的月视图网格（固定 6 行 × 7 列 = 42 格）。</summary>
    public static IReadOnlyList<CalendarDayCell> BuildMonth(
        int year,
        int month,
        WeekStartDay weekStartDay,
        DateTime today,
        DateTime? selectedDate)
    {
        var firstDay = new DateTime(year, month, 1);
        var leadingBlanks = GetWeekdayIndex(firstDay.DayOfWeek, weekStartDay);
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var todayDate = today.Date;
        var selected = selectedDate?.Date;

        var cells = new List<CalendarDayCell>(42);
        for (int index = 0; index < 42; index++)
        {
            var day = index - leadingBlanks + 1;
            if (day < 1 || day > daysInMonth)
            {
                cells.Add(new CalendarDayCell(null, false, false, false));
                continue;
            }

            var date = new DateTime(year, month, day);
            cells.Add(new CalendarDayCell(
                date,
                true,
                date == todayDate,
                selected is not null && date == selected.Value));
        }

        return cells;
    }

    /// <summary>切换到上一个月（处理跨年）。</summary>
    public static (int Year, int Month) GetPreviousMonth(int year, int month) =>
        month <= 1 ? (year - 1, 12) : (year, month - 1);

    /// <summary>切换到下一个月（处理跨年）。</summary>
    public static (int Year, int Month) GetNextMonth(int year, int month) =>
        month >= 12 ? (year + 1, 1) : (year, month + 1);
}
