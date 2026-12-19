using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

public interface IWidgetRepository
{
    Task<IReadOnlyList<WidgetInstance>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<WidgetInstance?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task UpsertAsync(WidgetInstance widget, CancellationToken cancellationToken = default);

    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}
