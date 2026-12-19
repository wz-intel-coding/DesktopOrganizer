using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>运行时配置（config.json）读写。</summary>
public interface IAppConfigurationService
{
    AppRuntimeConfig Current { get; }

    Task<AppRuntimeConfig> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppRuntimeConfig config, CancellationToken cancellationToken = default);
}
