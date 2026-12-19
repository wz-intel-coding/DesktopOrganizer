using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Widgets.Settings;

/// <summary>小组件通用外观设置基类（见 INTERFACES 6.4）。</summary>
public abstract class WidgetSettingsBase
{
    public double FontSize { get; set; } = 14;

    public string FontColor { get; set; } = "#FFFFFF";

    public double BackgroundOpacity { get; set; } = 0.35;
}

/// <summary>数字时钟配置（默认尺寸 320 × 120）。</summary>
public sealed class DigitalClockSettings : WidgetSettingsBase
{
    public DigitalClockSettings()
    {
        FontSize = 48;
        BackgroundOpacity = 0.35;
    }

    public bool Use24Hour { get; set; } = true;

    public bool ShowDate { get; set; } = true;

    public bool ShowWeekday { get; set; } = true;
}

/// <summary>模拟时钟配置（默认尺寸 220 × 220；表盘固定 12 小时制）。</summary>
public sealed class AnalogClockSettings : WidgetSettingsBase
{
    public AnalogClockSettings()
    {
        FontSize = 14;
        BackgroundOpacity = 0.25;
    }

    public bool ShowDate { get; set; }

    public bool ShowWeekday { get; set; }
}

/// <summary>桌面日历配置（默认尺寸 320 × 320）。</summary>
public sealed class CalendarSettings : WidgetSettingsBase
{
    public CalendarSettings()
    {
        FontSize = 14;
        BackgroundOpacity = 0.45;
    }

    public WeekStartDay WeekStartDay { get; set; } = WeekStartDay.Monday;
}

/// <summary>SettingsJson 序列化与容错解析（缺失字段取默认值，非法值回退默认并记录日志，无法解析整体回退）。</summary>
public static class WidgetSettingsCodec
{
    private static readonly JsonSerializerOptions SerializeOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly Regex ColorRegex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public static string Serialize(WidgetSettingsBase settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonSerializer.Serialize(settings, settings.GetType(), SerializeOptions);
    }

    public static WidgetSettingsBase Parse(WidgetType widgetType, string? json, IAppLogger? logger = null) => widgetType switch
    {
        WidgetType.DigitalClock => ParseDigitalClock(json, logger),
        WidgetType.AnalogClock => ParseAnalogClock(json, logger),
        WidgetType.Calendar => ParseCalendar(json, logger),
        _ => throw new ArgumentOutOfRangeException(nameof(widgetType), widgetType, "未知的小组件类型。")
    };

    public static DigitalClockSettings ParseDigitalClock(string? json, IAppLogger? logger = null)
    {
        var settings = new DigitalClockSettings();
        if (!TryOpen(json, logger, out var document))
        {
            return settings;
        }

        using (document)
        {
            var root = document!.RootElement;
            settings.Use24Hour = ReadBool(root, "use24Hour", settings.Use24Hour, logger);
            settings.ShowDate = ReadBool(root, "showDate", settings.ShowDate, logger);
            settings.ShowWeekday = ReadBool(root, "showWeekday", settings.ShowWeekday, logger);
            ApplyCommon(root, settings, logger);
        }

        return settings;
    }

    public static AnalogClockSettings ParseAnalogClock(string? json, IAppLogger? logger = null)
    {
        var settings = new AnalogClockSettings();
        if (!TryOpen(json, logger, out var document))
        {
            return settings;
        }

        using (document)
        {
            var root = document!.RootElement;
            settings.ShowDate = ReadBool(root, "showDate", settings.ShowDate, logger);
            settings.ShowWeekday = ReadBool(root, "showWeekday", settings.ShowWeekday, logger);
            ApplyCommon(root, settings, logger);
        }

        return settings;
    }

    public static CalendarSettings ParseCalendar(string? json, IAppLogger? logger = null)
    {
        var settings = new CalendarSettings();
        if (!TryOpen(json, logger, out var document))
        {
            return settings;
        }

        using (document)
        {
            var root = document!.RootElement;
            settings.WeekStartDay = ReadWeekStartDay(root, "weekStartDay", settings.WeekStartDay, logger);
            ApplyCommon(root, settings, logger);
        }

        return settings;
    }

    private static bool TryOpen(string? json, IAppLogger? logger, out JsonDocument? document)
    {
        document = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                document = null;
                logger?.Warn("小组件配置不是 JSON 对象，已回退默认配置");
                return false;
            }

            return true;
        }
        catch (JsonException ex)
        {
            logger?.Warn($"小组件配置 JSON 解析失败，已回退默认配置：{ex.Message}");
            return false;
        }
    }

    private static void ApplyCommon(JsonElement root, WidgetSettingsBase settings, IAppLogger? logger)
    {
        settings.FontSize = ReadFontSize(root, settings.FontSize, logger);
        settings.FontColor = ReadFontColor(root, settings.FontColor, logger);
        settings.BackgroundOpacity = ReadOpacity(root, settings.BackgroundOpacity, logger);
    }

    private static bool ReadBool(JsonElement root, string name, bool defaultValue, IAppLogger? logger)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return element.GetBoolean();
        }

        logger?.Warn($"小组件配置项 {name} 不是布尔值，已回退默认值 {defaultValue}");
        return defaultValue;
    }

    private static double ReadFontSize(JsonElement root, double defaultValue, IAppLogger? logger)
    {
        if (!root.TryGetProperty("fontSize", out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind == JsonValueKind.Number &&
            element.TryGetDouble(out var value) &&
            value >= 8 && value <= 256)
        {
            return value;
        }

        logger?.Warn($"小组件配置项 fontSize 非法，已回退默认值 {defaultValue}");
        return defaultValue;
    }

    private static string ReadFontColor(JsonElement root, string defaultValue, IAppLogger? logger)
    {
        if (!root.TryGetProperty("fontColor", out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            var value = element.GetString();
            if (!string.IsNullOrWhiteSpace(value) && ColorRegex.IsMatch(value))
            {
                return value;
            }
        }

        logger?.Warn($"小组件配置项 fontColor 非法，已回退默认值 {defaultValue}");
        return defaultValue;
    }

    private static double ReadOpacity(JsonElement root, double defaultValue, IAppLogger? logger)
    {
        if (!root.TryGetProperty("backgroundOpacity", out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind == JsonValueKind.Number &&
            element.TryGetDouble(out var value) &&
            value >= 0.0 && value <= 1.0)
        {
            return value;
        }

        logger?.Warn($"小组件配置项 backgroundOpacity 超出 0.0–1.0 范围或非法，已回退默认值 {defaultValue}");
        return defaultValue;
    }

    private static WeekStartDay ReadWeekStartDay(JsonElement root, string name, WeekStartDay defaultValue, IAppLogger? logger)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind == JsonValueKind.String &&
            Enum.TryParse<WeekStartDay>(element.GetString(), ignoreCase: true, out var value) &&
            Enum.IsDefined(typeof(WeekStartDay), value))
        {
            return value;
        }

        logger?.Warn($"小组件配置项 {name} 非法，已回退默认值 {defaultValue}");
        return defaultValue;
    }
}
