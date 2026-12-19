using System.Globalization;

namespace DesktopOrganizer.Widgets.Clock;

/// <summary>时钟文本与指针角度格式化纯函数（M4.2 / M4.3，便于单元测试）。</summary>
public static class ClockFormatter
{
    private static readonly string[] WeekdayNames =
    [
        "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"
    ];

    /// <summary>按 24 / 12 小时制格式化时间（HH:mm:ss 或 h:mm:ss）。</summary>
    public static string FormatTime(DateTime time, bool use24Hour) =>
        use24Hour
            ? time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
            : time.ToString("h:mm:ss", CultureInfo.InvariantCulture);

    public static string FormatDate(DateTime time) =>
        time.ToString("yyyy年M月d日", CultureInfo.InvariantCulture);

    public static string FormatWeekday(DateTime time) => WeekdayNames[(int)time.DayOfWeek];

    /// <summary>按显示开关组合日期与星期行；两者都关闭时返回空字符串。</summary>
    public static string FormatSubLine(DateTime time, bool showDate, bool showWeekday)
    {
        if (!showDate && !showWeekday)
        {
            return string.Empty;
        }

        if (showDate && showWeekday)
        {
            return $"{FormatDate(time)} {FormatWeekday(time)}";
        }

        return showDate ? FormatDate(time) : FormatWeekday(time);
    }

    /// <summary>计算模拟表盘时针 / 分针 / 秒针相对 12 点方向顺时针角度（度）。</summary>
    public static (double HourDegrees, double MinuteDegrees, double SecondDegrees) GetAnalogAngles(DateTime time)
    {
        var second = time.Second + time.Millisecond / 1000.0;
        var minute = time.Minute + second / 60.0;
        var hour = (time.Hour % 12) + minute / 60.0;
        return (hour * 30.0, minute * 6.0, second * 6.0);
    }
}
