using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>统一组件管理：添加、删除、显隐、锁定、布局保存与恢复。</summary>
public interface IWidgetManager
{
    Task<IReadOnlyList<WidgetInstance>> GetWidgetsAsync(CancellationToken cancellationToken = default);

    /// <summary>在指定显示器的默认位置创建组件实例并显示。</summary>
    Task<IDesktopWidget> AddAsync(WidgetType widgetType, string monitorId, CancellationToken cancellationToken = default);

    Task RemoveAsync(string widgetId, CancellationToken cancellationToken = default);

    Task SetVisibleAsync(string widgetId, bool visible, CancellationToken cancellationToken = default);

    Task SetLockedAsync(string widgetId, bool locked, CancellationToken cancellationToken = default);

    Task ShowAllAsync(CancellationToken cancellationToken = default);

    Task HideAllAsync(CancellationToken cancellationToken = default);

    /// <summary>保存全部组件的位置、尺寸、显示 / 锁定状态与配置。</summary>
    Task SaveLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>从数据库恢复全部组件并显示（IsVisible = true 的组件）。</summary>
    Task RestoreLayoutAsync(CancellationToken cancellationToken = default);
}
