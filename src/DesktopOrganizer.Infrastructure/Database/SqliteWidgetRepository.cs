using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using Microsoft.Data.Sqlite;

namespace DesktopOrganizer.Infrastructure.Database;

/// <summary>Widgets 表的 SQLite 仓储实现。</summary>
public sealed class SqliteWidgetRepository : IWidgetRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteWidgetRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<WidgetInstance>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var widgets = new List<WidgetInstance>();
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, WidgetType, MonitorId, X, Y, Width, Height,
                   IsVisible, IsLocked, SettingsJson
            FROM Widgets
            ORDER BY Id;
            """;
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            widgets.Add(ReadWidget(reader));
        }

        return widgets;
    }

    public async Task<WidgetInstance?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, WidgetType, MonitorId, X, Y, Width, Height,
                   IsVisible, IsLocked, SettingsJson
            FROM Widgets
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadWidget(reader) : null;
    }

    public async Task UpsertAsync(WidgetInstance widget, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(widget);
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Widgets (
                Id, WidgetType, MonitorId, X, Y, Width, Height,
                IsVisible, IsLocked, SettingsJson)
            VALUES (
                $id, $widgetType, $monitorId, $x, $y, $width, $height,
                $isVisible, $isLocked, $settingsJson)
            ON CONFLICT(Id) DO UPDATE SET
                WidgetType = excluded.WidgetType,
                MonitorId = excluded.MonitorId,
                X = excluded.X,
                Y = excluded.Y,
                Width = excluded.Width,
                Height = excluded.Height,
                IsVisible = excluded.IsVisible,
                IsLocked = excluded.IsLocked,
                SettingsJson = excluded.SettingsJson;
            """;
        command.Parameters.AddWithValue("$id", widget.Id);
        command.Parameters.AddWithValue("$widgetType", widget.WidgetType.ToString());
        command.Parameters.AddWithValue("$monitorId", widget.MonitorId);
        command.Parameters.AddWithValue("$x", widget.X);
        command.Parameters.AddWithValue("$y", widget.Y);
        command.Parameters.AddWithValue("$width", widget.Width);
        command.Parameters.AddWithValue("$height", widget.Height);
        command.Parameters.AddWithValue("$isVisible", widget.IsVisible ? 1 : 0);
        command.Parameters.AddWithValue("$isLocked", widget.IsLocked ? 1 : 0);
        command.Parameters.AddWithValue("$settingsJson", widget.SettingsJson);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var connection = _connectionFactory.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Widgets WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static WidgetInstance ReadWidget(SqliteDataReader reader) =>
        new()
        {
            Id = reader.GetString(0),
            WidgetType = ParseWidgetType(reader.GetString(1)),
            MonitorId = reader.GetString(2),
            X = reader.GetInt32(3),
            Y = reader.GetInt32(4),
            Width = reader.GetInt32(5),
            Height = reader.GetInt32(6),
            IsVisible = reader.GetInt64(7) == 1,
            IsLocked = reader.GetInt64(8) == 1,
            SettingsJson = reader.GetString(9)
        };

    private static WidgetType ParseWidgetType(string value)
    {
        if (Enum.TryParse<WidgetType>(value, ignoreCase: false, out var widgetType) &&
            Enum.IsDefined(typeof(WidgetType), widgetType))
        {
            return widgetType;
        }

        throw new InvalidOperationException($"数据库中存在无效的小组件类型：{value}");
    }
}
