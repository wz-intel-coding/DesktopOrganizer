using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Interfaces;

public interface IDesktopGroupRepository
{
    Task<IReadOnlyList<DesktopGroup>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<DesktopGroup?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task UpsertAsync(DesktopGroup group, CancellationToken cancellationToken = default);

    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}
