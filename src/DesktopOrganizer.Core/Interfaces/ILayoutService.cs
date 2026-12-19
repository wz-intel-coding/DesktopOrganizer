namespace DesktopOrganizer.Core.Interfaces;

/// <summary>布局保存、恢复与异常会话处理。</summary>
public interface ILayoutService
{
    /// <summary>上次会话是否异常退出（由 cache/session.lock 判定）。</summary>
    bool LastSessionCrashed { get; }

    /// <summary>保存当前分组与组件布局（各变更操作结束后调用，退出前也必须调用）。</summary>
    Task SaveLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>启动时恢复分组、图标归属、组件布局与显示状态。</summary>
    Task RestoreLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>异常退出后清理会话标记并以数据库为准对账桌面状态。</summary>
    Task CleanupAbnormalSessionAsync(CancellationToken cancellationToken = default);
}
