using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Infrastructure.Database;

namespace Core.Tests;

public sealed class AppSettingsServiceTests : IAsyncLifetime
{
    private readonly TempTestDirectory _temp = new();
    private readonly FakeLogger _logger = new();
    private SqliteAppSettingsRepository _repository = null!;

    public async Task InitializeAsync()
    {
        var factory = new SqliteConnectionFactory(_temp.Combine("desktop.db"));
        await new SqliteDatabaseInitializer(factory).InitializeAsync();
        _repository = new SqliteAppSettingsRepository(factory);
    }

    public Task DisposeAsync()
    {
        _temp.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task LoadAsync_WritesDefaults_WhenTableEmpty()
    {
        var service = new AppSettingsService(_repository, _logger);

        var preferences = await service.LoadAsync();

        Assert.False(preferences.AutoStart);
        Assert.Equal(AppTheme.Dark, preferences.Theme);
        Assert.Equal("zh-CN", preferences.Language);
        Assert.Equal("Default", preferences.DisplayMode);
        Assert.False(preferences.LayoutLocked);
        Assert.True(preferences.WidgetsVisible);
        Assert.True(preferences.GroupsVisible);
        Assert.False(preferences.DefaultGroupsInitialized);

        var stored = await _repository.GetAllAsync();
        Assert.Equal(8, stored.Count);
        Assert.Equal("false", stored[AppSettingsKeys.AutoStart]);
        Assert.Equal("Dark", stored[AppSettingsKeys.Theme]);
        Assert.Equal("zh-CN", stored[AppSettingsKeys.Language]);
        Assert.Equal("Default", stored[AppSettingsKeys.DisplayMode]);
        Assert.Equal("false", stored[AppSettingsKeys.LayoutLocked]);
        Assert.Equal("true", stored[AppSettingsKeys.WidgetsVisible]);
        Assert.Equal("true", stored[AppSettingsKeys.GroupsVisible]);
        Assert.Equal("false", stored[AppSettingsKeys.DefaultGroupsInitialized]);
        Assert.Empty(_logger.Warnings);
    }

    [Fact]
    public async Task SaveThenLoad_Roundtrips()
    {
        var service = new AppSettingsService(_repository, _logger);
        var preferences = new AppPreferences
        {
            AutoStart = true,
            Theme = AppTheme.Light,
            Language = "zh-CN",
            DisplayMode = "Compact",
            LayoutLocked = true,
            WidgetsVisible = false,
            GroupsVisible = false,
            DefaultGroupsInitialized = true
        };

        await service.SaveAsync(preferences);

        var reloadedService = new AppSettingsService(_repository, new FakeLogger());
        var reloaded = await reloadedService.LoadAsync();

        Assert.True(reloaded.AutoStart);
        Assert.Equal(AppTheme.Light, reloaded.Theme);
        Assert.Equal("zh-CN", reloaded.Language);
        Assert.Equal("Compact", reloaded.DisplayMode);
        Assert.True(reloaded.LayoutLocked);
        Assert.False(reloaded.WidgetsVisible);
        Assert.False(reloaded.GroupsVisible);
        Assert.True(reloaded.DefaultGroupsInitialized);
    }

    [Fact]
    public async Task LoadAsync_InvalidValues_FallBackToDefaults_AndWarns()
    {
        await _repository.SetAsync(AppSettingsKeys.Theme, "Purple");
        await _repository.SetAsync(AppSettingsKeys.AutoStart, "maybe");
        await _repository.SetAsync(AppSettingsKeys.Language, "   ");
        await _repository.SetAsync(AppSettingsKeys.WidgetsVisible, "not-a-bool");

        var service = new AppSettingsService(_repository, _logger);
        var preferences = await service.LoadAsync();

        Assert.Equal(AppTheme.Dark, preferences.Theme);
        Assert.False(preferences.AutoStart);
        Assert.Equal("zh-CN", preferences.Language);
        Assert.True(preferences.WidgetsVisible);
        Assert.Equal(4, _logger.Warnings.Count);

        // 非法值应被纠正回默认值写回数据库
        Assert.Equal("Dark", await _repository.GetAsync(AppSettingsKeys.Theme));
        Assert.Equal("false", await _repository.GetAsync(AppSettingsKeys.AutoStart));
        Assert.Equal("zh-CN", await _repository.GetAsync(AppSettingsKeys.Language));
        Assert.Equal("true", await _repository.GetAsync(AppSettingsKeys.WidgetsVisible));
    }
}
