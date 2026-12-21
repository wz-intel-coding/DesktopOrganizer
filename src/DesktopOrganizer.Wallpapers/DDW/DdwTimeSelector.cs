namespace DesktopOrganizer.Wallpapers.Ddw;

/// <summary>DDW 一天中的四个时段。</summary>
public enum DdwTimePeriod
{
    Sunrise,
    Day,
    Sunset,
    Night
}

/// <summary>按系统本地时间选出的 DDW 图片与下一次切换时间。</summary>
public sealed record DdwSelection(
    DdwTimePeriod Period,
    int ImageNumber,
    string EntryName,
    int SlotIndex,
    int SlotCount,
    DateTime NextTransitionLocal);

/// <summary>
/// M6.1 DDW 时段选择（纯函数）：不依赖定位 / 经纬度，使用固定本地时间窗口：
/// 日出 06:00–08:59、白天 09:00–16:59、日落 17:00–18:59、夜间 19:00–05:59；
/// 各时段内按经过时间比例顺序使用对应图片列表。
/// </summary>
public static class DdwTimeSelector
{
    private static readonly TimeSpan SunriseStart = TimeSpan.FromHours(6);
    private static readonly TimeSpan DayStart = TimeSpan.FromHours(9);
    private static readonly TimeSpan SunsetStart = TimeSpan.FromHours(17);
    private static readonly TimeSpan NightStart = TimeSpan.FromHours(19);
    private static readonly TimeSpan NightLength = TimeSpan.FromHours(11);

    public static DdwSelection Select(DdwTheme theme, DateTime localTime)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var timeOfDay = localTime.TimeOfDay;
        DdwTimePeriod period;
        DateTime periodStart;
        DateTime periodEnd;

        if (timeOfDay >= SunriseStart && timeOfDay < DayStart)
        {
            period = DdwTimePeriod.Sunrise;
            periodStart = localTime.Date.Add(SunriseStart);
            periodEnd = localTime.Date.Add(DayStart);
        }
        else if (timeOfDay >= DayStart && timeOfDay < SunsetStart)
        {
            period = DdwTimePeriod.Day;
            periodStart = localTime.Date.Add(DayStart);
            periodEnd = localTime.Date.Add(SunsetStart);
        }
        else if (timeOfDay >= SunsetStart && timeOfDay < NightStart)
        {
            period = DdwTimePeriod.Sunset;
            periodStart = localTime.Date.Add(SunsetStart);
            periodEnd = localTime.Date.Add(NightStart);
        }
        else
        {
            period = DdwTimePeriod.Night;
            periodStart = timeOfDay >= NightStart
                ? localTime.Date.Add(NightStart)
                : localTime.Date.AddDays(-1).Add(NightStart);
            periodEnd = periodStart.Add(NightLength);
        }

        var slots = ResolveSlots(theme, period);
        var totalSeconds = Math.Max(1.0, (periodEnd - periodStart).TotalSeconds);
        var elapsedSeconds = Math.Clamp((localTime - periodStart).TotalSeconds, 0, totalSeconds - 0.0001);
        var slotCount = slots.Count;
        var slotIndex = Math.Clamp((int)Math.Floor(elapsedSeconds / totalSeconds * slotCount), 0, slotCount - 1);
        var nextTransition = periodStart.AddSeconds(totalSeconds * (slotIndex + 1) / slotCount);
        var slot = slots[slotIndex];

        return new DdwSelection(period, slot.Number, slot.EntryName, slotIndex, slotCount, nextTransition);
    }

    public static string GetPeriodDisplayName(DdwTimePeriod period) => period switch
    {
        DdwTimePeriod.Sunrise => "日出",
        DdwTimePeriod.Day => "白天",
        DdwTimePeriod.Sunset => "日落",
        _ => "夜间"
    };

    private static IReadOnlyList<DdwImageSlot> ResolveSlots(DdwTheme theme, DdwTimePeriod period)
    {
        var preferred = GetImages(theme, period);
        if (preferred.Count > 0)
        {
            return preferred;
        }

        // 当前时段列表为空时按固定顺序回退到其它非空列表
        foreach (var fallback in new[]
                 {
                     DdwTimePeriod.Day,
                     DdwTimePeriod.Sunrise,
                     DdwTimePeriod.Sunset,
                     DdwTimePeriod.Night
                 })
        {
            var slots = GetImages(theme, fallback);
            if (slots.Count > 0)
            {
                return slots;
            }
        }

        throw new InvalidOperationException("DDW 主题没有可用图片。");
    }

    private static IReadOnlyList<DdwImageSlot> GetImages(DdwTheme theme, DdwTimePeriod period) => period switch
    {
        DdwTimePeriod.Sunrise => theme.SunriseImages,
        DdwTimePeriod.Day => theme.DayImages,
        DdwTimePeriod.Sunset => theme.SunsetImages,
        _ => theme.NightImages
    };
}
