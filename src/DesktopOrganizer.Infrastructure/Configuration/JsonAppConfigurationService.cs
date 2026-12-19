using System.Text.Json;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Infrastructure.Configuration;

/// <summary>
/// config.json 读写：文件缺失时生成默认配置；文件损坏时备份到 cache 目录并回退默认值。
/// </summary>
public sealed class JsonAppConfigurationService : IAppConfigurationService
{
    private readonly string _configPath;
    private readonly string _backupDirectory;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AppRuntimeConfig Current { get; private set; } = new();

    /// <summary>最近一次加载配置时的告警信息（如文件损坏已回退默认值）。</summary>
    public string? LastLoadWarning { get; private set; }

    public JsonAppConfigurationService(string configPath, string backupDirectory)
    {
        if (string.IsNullOrWhiteSpace(configPath))
        {
            throw new ArgumentException("配置文件路径不能为空。", nameof(configPath));
        }

        if (string.IsNullOrWhiteSpace(backupDirectory))
        {
            throw new ArgumentException("备份目录不能为空。", nameof(backupDirectory));
        }

        _configPath = configPath;
        _backupDirectory = backupDirectory;
    }

    public async Task<AppRuntimeConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastLoadWarning = null;

        if (!File.Exists(_configPath))
        {
            Current = new AppRuntimeConfig();
            await SaveAsync(Current, cancellationToken);
            return Current;
        }

        try
        {
            var json = await File.ReadAllTextAsync(_configPath, cancellationToken);
            var config = JsonSerializer.Deserialize<AppRuntimeConfig>(json, _jsonOptions) ?? new AppRuntimeConfig();
            Normalize(config);
            Current = config;
            return Current;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            var backupPath = TryBackupCorruptFile();
            LastLoadWarning = backupPath is null
                ? $"配置文件读取失败（{ex.Message}），已回退默认配置。"
                : $"配置文件损坏或无法读取（{ex.Message}），已备份到 {backupPath} 并回退默认配置。";

            Current = new AppRuntimeConfig();
            await SaveAsync(Current, cancellationToken);
            return Current;
        }
    }

    public async Task SaveAsync(AppRuntimeConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        cancellationToken.ThrowIfCancellationRequested();

        var directory = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(config, _jsonOptions);
        var tempPath = _configPath + ".tmp";
        await File.WriteAllTextAsync(tempPath, json, cancellationToken);
        File.Move(tempPath, _configPath, overwrite: true);
        Current = config;
    }

    private static void Normalize(AppRuntimeConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.LogLevel))
        {
            config.LogLevel = "Information";
        }
        else
        {
            config.LogLevel = config.LogLevel.Trim();
        }

        if (config.LogRetentionDays < 1)
        {
            config.LogRetentionDays = 7;
        }
    }

    private string? TryBackupCorruptFile()
    {
        try
        {
            Directory.CreateDirectory(_backupDirectory);
            var backupPath = Path.Combine(_backupDirectory, $"config.corrupt.{DateTime.Now:yyyyMMddHHmmssfff}.json");
            File.Copy(_configPath, backupPath, overwrite: true);
            return backupPath;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
