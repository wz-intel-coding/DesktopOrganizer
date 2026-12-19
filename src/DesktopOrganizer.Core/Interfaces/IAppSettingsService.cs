using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

/// <summary>全局配置（AppSettings 表）读写。</summary>
public interface IAppSettingsService
{
    Task<AppPreferences> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppPreferences preferences, CancellationToken cancellationToken = default);
}
