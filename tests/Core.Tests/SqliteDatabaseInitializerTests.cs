using DesktopOrganizer.Infrastructure.Database;

namespace Core.Tests;

public sealed class SqliteDatabaseInitializerTests : IDisposable
{
    private readonly TempTestDirectory _temp = new();

    [Fact]
    public async Task InitializeAsync_CreatesAllTablesAndSetsSchemaVersion()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        var initializer = new SqliteDatabaseInitializer(factory);

        await initializer.InitializeAsync();

        await using var connection = factory.CreateConnection();

        var tableNames = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name;";
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tableNames.Add(reader.GetString(0));
            }
        }

        Assert.Contains("AppSettings", tableNames);
        Assert.Contains("DesktopGroups", tableNames);
        Assert.Contains("DesktopItems", tableNames);
        Assert.Contains("Widgets", tableNames);

        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        Assert.Equal(1, Convert.ToInt32(await versionCommand.ExecuteScalarAsync()));

        using var foreignKeysCommand = connection.CreateCommand();
        foreignKeysCommand.CommandText = "PRAGMA foreign_keys;";
        Assert.Equal(1, Convert.ToInt32(await foreignKeysCommand.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task InitializeAsync_IsIdempotent()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        var initializer = new SqliteDatabaseInitializer(factory);

        await initializer.InitializeAsync();
        await initializer.InitializeAsync();

        await using var connection = factory.CreateConnection();
        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        Assert.Equal(1, Convert.ToInt32(await versionCommand.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task InitializeAsync_Throws_WhenDatabaseVersionIsNewer()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await using (var connection = factory.CreateConnection())
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99;";
            await command.ExecuteNonQueryAsync();
        }

        var initializer = new SqliteDatabaseInitializer(factory);
        await Assert.ThrowsAsync<InvalidOperationException>(() => initializer.InitializeAsync());
    }

    public void Dispose() => _temp.Dispose();
}
