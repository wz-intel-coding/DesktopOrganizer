namespace DesktopOrganizer.Core.Interfaces;

/// <summary>开机启动（当前用户注册表 Run 项）。</summary>
public interface IAutoStartService
{
    Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default);

    Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
}
