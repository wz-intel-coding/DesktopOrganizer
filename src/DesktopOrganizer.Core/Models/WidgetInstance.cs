namespace DesktopOrganizer.Core.Models;

/// <summary>小组件类型（数据库中存枚举名）。</summary>
public enum WidgetType
{
    DigitalClock,
    AnalogClock,
    Calendar
}

/// <summary>小组件实例，对应 Widgets 表。</summary>
public sealed class WidgetInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public WidgetType WidgetType { get; set; }

    public string MonitorId { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public bool IsVisible { get; set; } = true;

    public bool IsLocked { get; set; }

    public string SettingsJson { get; set; } = "{}";
}
