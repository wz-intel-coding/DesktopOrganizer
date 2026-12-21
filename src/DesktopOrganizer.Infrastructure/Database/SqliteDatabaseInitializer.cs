using DesktopOrganizer.Core.Interfaces;

namespace DesktopOrganizer.Infrastructure.Database;

/// <summary>创建 SQLite 数据库结构并维护 user_version 架构版本号。</summary>
public sealed class SqliteDatabaseInitializer : IDatabaseInitializer
{
    public const int SchemaVersion = 1;

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS DesktopGroups (
            Id              TEXT    NOT NULL PRIMARY KEY,
            Name            TEXT    NOT NULL,
            X               INTEGER NOT NULL DEFAULT 0,
            Y               INTEGER NOT NULL DEFAULT 0,
            Width           INTEGER NOT NULL,
            Height          INTEGER NOT NULL,
            MonitorId       TEXT    NOT NULL,
            BackgroundColor TEXT    NOT NULL DEFAULT '#1F2A37',
            Opacity         REAL    NOT NULL DEFAULT 0.6 CHECK (Opacity >= 0.0 AND Opacity <= 1.0),
            IsCollapsed     INTEGER NOT NULL DEFAULT 0 CHECK (IsCollapsed IN (0, 1)),
            IsLocked        INTEGER NOT NULL DEFAULT 0 CHECK (IsLocked IN (0, 1)),
            SortOrder       INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE IF NOT EXISTS DesktopItems (
            Id          TEXT    NOT NULL PRIMARY KEY,
            -- 列名沿用 FilePath 保持兼容；实际存储 DesktopIconInfo.Key（文件路径或系统虚拟图标 shell:<PIDL 十六进制>）
            FilePath    TEXT    NOT NULL COLLATE NOCASE UNIQUE,
            DisplayName TEXT    NOT NULL,
            GroupId     TEXT    NOT NULL,
            SortOrder   INTEGER NOT NULL DEFAULT 0,
            FOREIGN KEY (GroupId) REFERENCES DesktopGroups (Id) ON DELETE CASCADE
        );

        CREATE INDEX IF NOT EXISTS IX_DesktopItems_GroupId_SortOrder
            ON DesktopItems (GroupId, SortOrder);

        CREATE TABLE IF NOT EXISTS Widgets (
            Id           TEXT    NOT NULL PRIMARY KEY,
            WidgetType   TEXT    NOT NULL CHECK (WidgetType IN ('DigitalClock', 'AnalogClock', 'Calendar')),
            MonitorId    TEXT    NOT NULL,
            X            INTEGER NOT NULL DEFAULT 0,
            Y            INTEGER NOT NULL DEFAULT 0,
            Width        INTEGER NOT NULL,
            Height       INTEGER NOT NULL,
            IsVisible    INTEGER NOT NULL DEFAULT 1 CHECK (IsVisible IN (0, 1)),
            IsLocked     INTEGER NOT NULL DEFAULT 0 CHECK (IsLocked IN (0, 1)),
            SettingsJson TEXT    NOT NULL DEFAULT '{}'
        );

        CREATE TABLE IF NOT EXISTS AppSettings (
            Key   TEXT NOT NULL PRIMARY KEY,
            Value TEXT NOT NULL
        );
        """;

    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteDatabaseInitializer(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _connectionFactory.CreateConnection();

        int currentVersion;
        using (var versionCommand = connection.CreateCommand())
        {
            versionCommand.CommandText = "PRAGMA user_version;";
            currentVersion = Convert.ToInt32(versionCommand.ExecuteScalar());
        }

        if (currentVersion > SchemaVersion)
        {
            throw new InvalidOperationException(
                $"数据库版本（{currentVersion}）高于当前程序支持的版本（{SchemaVersion}），请升级程序后再试。");
        }

        using (var transaction = connection.BeginTransaction())
        {
            using var schemaCommand = connection.CreateCommand();
            schemaCommand.Transaction = transaction;
            schemaCommand.CommandText = SchemaSql;
            schemaCommand.ExecuteNonQuery();
            transaction.Commit();
        }

        if (currentVersion < SchemaVersion)
        {
            using var updateVersionCommand = connection.CreateCommand();
            updateVersionCommand.CommandText = $"PRAGMA user_version = {SchemaVersion};";
            updateVersionCommand.ExecuteNonQuery();
        }

        return Task.CompletedTask;
    }
}
