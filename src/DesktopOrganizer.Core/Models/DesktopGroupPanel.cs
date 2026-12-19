namespace DesktopOrganizer.Core.Models;

/// <summary>分组面板描述（渲染层输入）。</summary>
public sealed record DesktopGroupPanel(
    string GroupId,
    string Name,
    string MonitorId,
    int X,
    int Y,
    int Width,
    int Height,
    string BackgroundColor,
    double Opacity,
    bool IsCollapsed,
    bool IsLocked);
