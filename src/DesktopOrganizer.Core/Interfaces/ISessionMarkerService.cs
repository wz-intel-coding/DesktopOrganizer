namespace DesktopOrganizer.Core.Interfaces;

/// <summary>
/// 会话标记：启动时检测并写入 cache/session.lock，正常退出时删除。
/// 下次启动发现残留标记即表示上次会话异常退出。
/// </summary>
public interface ISessionMarkerService
{
    /// <summary>本次启动检测到上次会话未正常退出。</summary>
    bool LastSessionCrashed { get; }

    /// <summary>上次异常退出遗留的会话标记内容；没有则为 null。</summary>
    string? PreviousSessionInfo { get; }

    /// <summary>检测上次会话残留并写入当前会话标记。</summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>正常退出时删除当前会话标记。</summary>
    Task MarkCleanExitAsync(CancellationToken cancellationToken = default);
}
