using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Infrastructure.Configuration;

namespace Core.Tests;

public sealed class JsonAppConfigurationServiceTests : IDisposable
{
    private readonly TempTestDirectory _temp = new();

    [Fact]
    public async Task LoadAsync_CreatesDefaultConfig_WhenMissing()
    {
        var configPath = _temp.Combine("config.json");
        var backupDirectory = _temp.Combine("cache");
        var service = new JsonAppConfigurationService(configPath, backupDirectory);

        var config = await service.LoadAsync();

        Assert.True(File.Exists(configPath));
        Assert.Equal("Information", config.LogLevel);
        Assert.Equal(7, config.LogRetentionDays);
        Assert.Null(config.MainWindow);
        Assert.Null(service.LastLoadWarning);

        var json = await File.ReadAllTextAsync(configPath);
        Assert.Contains("\"logLevel\": \"Information\"", json);
        Assert.Contains("\"logRetentionDays\": 7", json);
    }

    [Fact]
    public async Task SaveThenLoad_Roundtrips_WithCamelCase()
    {
        var configPath = _temp.Combine("config.json");
        var backupDirectory = _temp.Combine("cache");
        var service = new JsonAppConfigurationService(configPath, backupDirectory);
        var config = new AppRuntimeConfig
        {
            LogLevel = "Debug",
            LogRetentionDays = 30,
            MainWindow = new MainWindowPlacement
            {
                Left = 120.5,
                Top = 80,
                Width = 1000,
                Height = 700,
                IsMaximized = true
            }
        };

        await service.SaveAsync(config);

        var reloadService = new JsonAppConfigurationService(configPath, backupDirectory);
        var reloaded = await reloadService.LoadAsync();

        Assert.Equal("Debug", reloaded.LogLevel);
        Assert.Equal(30, reloaded.LogRetentionDays);
        Assert.NotNull(reloaded.MainWindow);
        Assert.Equal(120.5, reloaded.MainWindow.Left, 3);
        Assert.Equal(80, reloaded.MainWindow.Top, 3);
        Assert.Equal(1000, reloaded.MainWindow.Width, 3);
        Assert.Equal(700, reloaded.MainWindow.Height, 3);
        Assert.True(reloaded.MainWindow.IsMaximized);

        var json = await File.ReadAllTextAsync(configPath);
        Assert.Contains("\"mainWindow\"", json);
        Assert.Contains("\"isMaximized\": true", json);
    }

    [Fact]
    public async Task LoadAsync_CorruptJson_BacksUpAndFallsBackToDefaults()
    {
        var configPath = _temp.Combine("config.json");
        var backupDirectory = _temp.Combine("cache");
        await File.WriteAllTextAsync(configPath, "{ this is not valid json");
        var service = new JsonAppConfigurationService(configPath, backupDirectory);

        var config = await service.LoadAsync();

        Assert.Equal("Information", config.LogLevel);
        Assert.Equal(7, config.LogRetentionDays);
        Assert.NotNull(service.LastLoadWarning);

        var backups = Directory.GetFiles(backupDirectory, "config.corrupt.*.json");
        Assert.Single(backups);

        // 原配置文件应被重建为有效的默认配置
        var rewriteService = new JsonAppConfigurationService(configPath, backupDirectory);
        var reloaded = await rewriteService.LoadAsync();
        Assert.Null(rewriteService.LastLoadWarning);
        Assert.Equal("Information", reloaded.LogLevel);
    }

    [Fact]
    public async Task LoadAsync_NormalizesInvalidValues()
    {
        var configPath = _temp.Combine("config.json");
        var backupDirectory = _temp.Combine("cache");
        await File.WriteAllTextAsync(configPath, "{\"logLevel\":\"   \",\"logRetentionDays\":0}");
        var service = new JsonAppConfigurationService(configPath, backupDirectory);

        var config = await service.LoadAsync();

        Assert.Equal("Information", config.LogLevel);
        Assert.Equal(7, config.LogRetentionDays);
        Assert.Null(service.LastLoadWarning);
    }

    public void Dispose() => _temp.Dispose();
}
