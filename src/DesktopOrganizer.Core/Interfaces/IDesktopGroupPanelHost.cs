using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>分组面板宿主：显示 / 更新 / 隐藏桌面分组背景面板（位于桌面图标后方）。</summary>
public interface IDesktopGroupPanelHost
{
    Task ShowPanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default);

    Task UpdatePanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default);

    Task HidePanelAsync(string groupId, CancellationToken cancellationToken = default);

    Task HideAllPanelsAsync(CancellationToken cancellationToken = default);
}
