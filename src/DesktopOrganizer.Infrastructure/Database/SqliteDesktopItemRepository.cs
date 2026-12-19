using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using Microsoft.Data.Sqlite;

namespace DesktopOrganizer.Infrastructure.Database;

/// <summary>DesktopItems 表的 SQLite 仓储实现。</summary>
public sealed class SqliteDesktopItemRepository : IDesktopItemRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteDesktopItemRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = new List<DesktopItem>();
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, FilePath, DisplayName, GroupId, SortOrder
            FROM DesktopItems
            ORDER BY GroupId, SortOrder, DisplayName;
            """;
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadItem(reader));
        }

        return items;
    }

    public async Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default)
    {
        var items = new List<DesktopItem>();
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, FilePath, DisplayName, GroupId, SortOrder
            FROM DesktopItems
            WHERE GroupId = $groupId
            ORDER BY SortOrder, DisplayName;
            """;
        command.Parameters.AddWithValue("$groupId", groupId);
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadItem(reader));
        }

        return items;
    }

    public async Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, FilePath, DisplayName, GroupId, SortOrder
            FROM DesktopItems
            WHERE FilePath = $filePath
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$filePath", filePath);
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadItem(reader) : null;
    }

    public async Task UpsertAsync(DesktopItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO DesktopItems (Id, FilePath, DisplayName, GroupId, SortOrder)
            VALUES ($id, $filePath, $displayName, $groupId, $sortOrder)
            ON CONFLICT(Id) DO UPDATE SET
                FilePath = excluded.FilePath,
                DisplayName = excluded.DisplayName,
                GroupId = excluded.GroupId,
                SortOrder = excluded.SortOrder;
            """;
        command.Parameters.AddWithValue("$id", item.Id);
        command.Parameters.AddWithValue("$filePath", item.FilePath);
        command.Parameters.AddWithValue("$displayName", item.DisplayName);
        command.Parameters.AddWithValue("$groupId", item.GroupId);
        command.Parameters.AddWithValue("$sortOrder", item.SortOrder);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteByFilePathAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM DesktopItems WHERE FilePath = $filePath;";
        command.Parameters.AddWithValue("$filePath", filePath);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateSortOrdersAsync(
        string groupId,
        IReadOnlyDictionary<string, int> sortOrderByItemId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sortOrderByItemId);

        await using var connection = _connectionFactory.CreateConnection();
        using var transaction = connection.BeginTransaction();
        foreach (var pair in sortOrderByItemId)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE DesktopItems
                SET SortOrder = $sortOrder
                WHERE Id = $id AND GroupId = $groupId;
                """;
            command.Parameters.AddWithValue("$sortOrder", pair.Value);
            command.Parameters.AddWithValue("$id", pair.Key);
            command.Parameters.AddWithValue("$groupId", groupId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        transaction.Commit();
    }

    private static DesktopItem ReadItem(SqliteDataReader reader) =>
        new()
        {
            Id = reader.GetString(0),
            FilePath = reader.GetString(1),
            DisplayName = reader.GetString(2),
            GroupId = reader.GetString(3),
            SortOrder = reader.GetInt32(4)
        };
}
