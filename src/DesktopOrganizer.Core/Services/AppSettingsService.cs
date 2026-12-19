using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>
/// 全局配置读写服务：把 AppPreferences 映射为 AppSettings 键值表。
/// 缺失键写入默认值；非法值回退默认值并记录警告。
/// </summary>
public sealed class AppSettingsService : IAppSettingsService
{
    private readonly IAppSettingsRepository _repository;
    private readonly IAppLogger _logger;

    public AppSettingsService(IAppSettingsRepository repository, IAppLogger logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<AppPreferences> LoadAsync(CancellationToken cancellationToken = default)
    {
        var values = await _repository.GetAllAsync(cancellationToken);
        var defaults = new AppPreferences();
        var preferences = new AppPreferences();
        var corrections = new List<KeyValuePair<string, string>>();

        preferences.AutoStart = ReadBool(values, AppSettingsKeys.AutoStart, defaults.AutoStart, corrections);
        preferences.Theme = ReadTheme(values, defaults.Theme, corrections);
        preferences.Language = ReadString(values, AppSettingsKeys.Language, defaults.Language, corrections);
        preferences.DisplayMode = ReadString(values, AppSettingsKeys.DisplayMode, defaults.DisplayMode, corrections);
        preferences.LayoutLocked = ReadBool(values, AppSettingsKeys.LayoutLocked, defaults.LayoutLocked, corrections);
        preferences.WidgetsVisible = ReadBool(values, AppSettingsKeys.WidgetsVisible, defaults.WidgetsVisible, corrections);
        preferences.GroupsVisible = ReadBool(values, AppSettingsKeys.GroupsVisible, defaults.GroupsVisible, corrections);

        foreach (var pair in corrections)
        {
            await _repository.SetAsync(pair.Key, pair.Value, cancellationToken);
        }

        return preferences;
    }

    public async Task SaveAsync(AppPreferences preferences, CancellationToken cancellationToken = default)
    {
        await _repository.SetAsync(AppSettingsKeys.AutoStart, ToBooleanString(preferences.AutoStart), cancellationToken);
        await _repository.SetAsync(AppSettingsKeys.Theme, preferences.Theme.ToString(), cancellationToken);
        await _repository.SetAsync(AppSettingsKeys.Language, preferences.Language, cancellationToken);
        await _repository.SetAsync(AppSettingsKeys.DisplayMode, preferences.DisplayMode, cancellationToken);
        await _repository.SetAsync(AppSettingsKeys.LayoutLocked, ToBooleanString(preferences.LayoutLocked), cancellationToken);
        await _repository.SetAsync(AppSettingsKeys.WidgetsVisible, ToBooleanString(preferences.WidgetsVisible), cancellationToken);
        await _repository.SetAsync(AppSettingsKeys.GroupsVisible, ToBooleanString(preferences.GroupsVisible), cancellationToken);
    }

    private bool ReadBool(
        IReadOnlyDictionary<string, string> values,
        string key,
        bool defaultValue,
        List<KeyValuePair<string, string>> corrections)
    {
        if (!values.TryGetValue(key, out var raw))
        {
            corrections.Add(new KeyValuePair<string, string>(key, ToBooleanString(defaultValue)));
            return defaultValue;
        }

        if (bool.TryParse(raw, out var parsed))
        {
            return parsed;
        }

        _logger.Warn($"配置项 {key} 的值 \"{raw}\" 非法，已回退默认值 {ToBooleanString(defaultValue)}");
        corrections.Add(new KeyValuePair<string, string>(key, ToBooleanString(defaultValue)));
        return defaultValue;
    }

    private AppTheme ReadTheme(
        IReadOnlyDictionary<string, string> values,
        AppTheme defaultValue,
        List<KeyValuePair<string, string>> corrections)
    {
        const string key = AppSettingsKeys.Theme;
        if (!values.TryGetValue(key, out var raw))
        {
            corrections.Add(new KeyValuePair<string, string>(key, defaultValue.ToString()));
            return defaultValue;
        }

        if (Enum.TryParse<AppTheme>(raw, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(AppTheme), parsed))
        {
            return parsed;
        }

        _logger.Warn($"配置项 {key} 的值 \"{raw}\" 非法，已回退默认值 {defaultValue}");
        corrections.Add(new KeyValuePair<string, string>(key, defaultValue.ToString()));
        return defaultValue;
    }

    private string ReadString(
        IReadOnlyDictionary<string, string> values,
        string key,
        string defaultValue,
        List<KeyValuePair<string, string>> corrections)
    {
        if (!values.TryGetValue(key, out var raw))
        {
            corrections.Add(new KeyValuePair<string, string>(key, defaultValue));
            return defaultValue;
        }

        if (!string.IsNullOrWhiteSpace(raw))
        {
            return raw;
        }

        _logger.Warn($"配置项 {key} 为空，已回退默认值 \"{defaultValue}\"");
        corrections.Add(new KeyValuePair<string, string>(key, defaultValue));
        return defaultValue;
    }

    private static string ToBooleanString(bool value) => value ? "true" : "false";
}
