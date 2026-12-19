using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>显示器信息与变化通知。</summary>
public interface IMonitorService
{
    IReadOnlyList<MonitorDescriptor> GetMonitors();

    MonitorDescriptor GetPrimaryMonitor();

    event EventHandler? MonitorsChanged;
}
