using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using Microsoft.Data.Sqlite;

namespace DesktopOrganizer.Infrastructure.Database;

/// <summary>DesktopGroups 表的 SQLite 仓储实现。</summary>
public sealed class SqliteDesktopGroupRepository : IDesktopGroupRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteDesktopGroupRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<DesktopGroup>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var groups = new List<DesktopGroup>();
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, X, Y, Width, Height, MonitorId, BackgroundColor,
                   Opacity, IsCollapsed, IsLocked, SortOrder
            FROM DesktopGroups
            ORDER BY SortOrder, Name;
            """;
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            groups.Add(ReadGroup(reader));
        }

        return groups;
    }

    public async Task<DesktopGroup?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Name, X, Y, Width, Height, MonitorId, BackgroundColor,
                   Opacity, IsCollapsed, IsLocked, SortOrder
            FROM DesktopGroups
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadGroup(reader) : null;
    }

    public async Task UpsertAsync(DesktopGroup group, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(group);
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO DesktopGroups (
                Id, Name, X, Y, Width, Height, MonitorId, BackgroundColor,
                Opacity, IsCollapsed, IsLocked, SortOrder)
            VALUES (
                $id, $name, $x, $y, $width, $height, $monitorId, $backgroundColor,
                $opacity, $isCollapsed, $isLocked, $sortOrder)
            ON CONFLICT(Id) DO UPDATE SET
                Name = excluded.Name,
                X = excluded.X,
                Y = excluded.Y,
                Width = excluded.Width,
                Height = excluded.Height,
                MonitorId = excluded.MonitorId,
                BackgroundColor = excluded.BackgroundColor,
                Opacity = excluded.Opacity,
                IsCollapsed = excluded.IsCollapsed,
                IsLocked = excluded.IsLocked,
                SortOrder = excluded.SortOrder;
            """;
        command.Parameters.AddWithValue("$id", group.Id);
        command.Parameters.AddWithValue("$name", group.Name);
        command.Parameters.AddWithValue("$x", group.X);
        command.Parameters.AddWithValue("$y", group.Y);
        command.Parameters.AddWithValue("$width", group.Width);
        command.Parameters.AddWithValue("$height", group.Height);
        command.Parameters.AddWithValue("$monitorId", group.MonitorId);
        command.Parameters.AddWithValue("$backgroundColor", group.BackgroundColor);
        command.Parameters.AddWithValue("$opacity", group.Opacity);
        command.Parameters.AddWithValue("$isCollapsed", group.IsCollapsed ? 1 : 0);
        command.Parameters.AddWithValue("$isLocked", group.IsLocked ? 1 : 0);
        command.Parameters.AddWithValue("$sortOrder", group.SortOrder);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM DesktopGroups WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static DesktopGroup ReadGroup(SqliteDataReader reader) =>
        new()
        {
            Id = reader.GetString(0),
            Name = reader.GetString(1),
            X = reader.GetInt32(2),
            Y = reader.GetInt32(3),
            Width = reader.GetInt32(4),
            Height = reader.GetInt32(5),
            MonitorId = reader.GetString(6),
            BackgroundColor = reader.GetString(7),
            Opacity = reader.GetDouble(8),
            IsCollapsed = reader.GetInt64(9) == 1,
            IsLocked = reader.GetInt64(10) == 1,
            SortOrder = reader.GetInt32(11)
        };
}
