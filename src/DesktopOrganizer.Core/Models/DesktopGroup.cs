namespace DesktopOrganizer.Core.Models;

/// <summary>桌面分组，对应 DesktopGroups 表。</summary>
public sealed class DesktopGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public string MonitorId { get; set; } = string.Empty;

    public string BackgroundColor { get; set; } = "#1F2A37";

    public double Opacity { get; set; } = 0.60;

    public bool IsCollapsed { get; set; }

    public bool IsLocked { get; set; }

    public int SortOrder { get; set; }
}
