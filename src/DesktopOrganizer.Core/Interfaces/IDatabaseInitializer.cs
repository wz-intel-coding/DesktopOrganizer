namespace DesktopOrganizer.Core.Interfaces;

/// <summary>数据库初始化与架构版本升级。</summary>
public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
