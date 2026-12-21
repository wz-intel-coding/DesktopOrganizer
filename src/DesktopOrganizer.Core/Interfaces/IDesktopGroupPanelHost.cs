using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>分组面板宿主：显示 / 更新 / 隐藏桌面分组背景面板（位于桌面图标后方）。</summary>
public interface IDesktopGroupPanelHost
{
    /// <summary>用户通过桌面分组标题栏右键菜单请求操作；由上层显示对话框 / 执行数据变更。</summary>
    event EventHandler<DesktopGroupActionRequestedEventArgs>? ActionRequested;

    /// <summary>用户拖动标题栏移动或拖动边缘缩放分组的最终结果（M3.2）；由上层保存并重排图标。</summary>
    event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanged;

    /// <summary>
    /// 用户拖动 / 缩放分组过程中的实时边界（节流后触发）：仅用于图标实时跟随预览，
    /// 不落库；拖动结束时仍以 <see cref="BoundsChanged"/> 为最终结果。
    /// </summary>
    event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanging;

    Task ShowPanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default);

    Task UpdatePanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default);

    Task HidePanelAsync(string groupId, CancellationToken cancellationToken = default);

    Task HideAllPanelsAsync(CancellationToken cancellationToken = default);
}
