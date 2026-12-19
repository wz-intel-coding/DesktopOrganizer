using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>桌面目录文件监控（用户桌面与公共桌面）。</summary>
public interface IDesktopFileMonitor
{
    event EventHandler<DesktopFileChangedEventArgs>? Changed;

    void Start();

    void Stop();
}
