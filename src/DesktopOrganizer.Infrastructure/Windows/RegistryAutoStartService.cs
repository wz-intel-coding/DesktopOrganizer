using System.IO;
using DesktopOrganizer.Core.Interfaces;
using Microsoft.Win32;

namespace DesktopOrganizer.Infrastructure.Windows;

/// <summary>
/// M5.1 开机启动：读写当前用户注册表 <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>
/// 下的 <c>DesktopOrganizer</c> 项（无需管理员权限），写入的命令行带 <c>--autostart</c> 参数，
/// 应用据此在登录启动时静默驻留系统托盘。
/// </summary>
public sealed class RegistryAutoStartService : IAutoStartService
{
    public const string DefaultValueName = "DesktopOrganizer";
    public const string DefaultRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string AutoStartArgument = "--autostart";

    private readonly string _valueName;
    private readonly string _runKeyPath;
    private readonly string? _executablePathOverride;
    private readonly IAppLogger? _logger;

    public RegistryAutoStartService(
        string? executablePath = null,
        string? runKeyPath = null,
        string valueName = DefaultValueName,
        IAppLogger? logger = null)
    {
        _executablePathOverride = executablePath;
        _runKeyPath = string.IsNullOrWhiteSpace(runKeyPath) ? DefaultRunKeyPath : runKeyPath;
        _valueName = string.IsNullOrWhiteSpace(valueName) ? DefaultValueName : valueName;
        _logger = logger;
    }

    /// <summary>
    /// 以注册表实际状态为准：仅当启动项存在且指向当前可执行文件时视为已开启
    /// （程序目录迁移后旧路径不会误判为已开启）。
    /// </summary>
    public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: false);
            var value = key?.GetValue(_valueName) as string;
            return Task.FromResult(!string.IsNullOrWhiteSpace(value) && PointsToCurrentExecutable(value));
        }
        catch (Exception ex)
        {
            _logger?.Warn($"读取开机启动状态失败：{ex.Message}");
            return Task.FromResult(false);
        }
    }

    public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (enabled)
        {
            var executablePath = ResolveExecutablePath();
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new InvalidOperationException("无法确定当前可执行文件路径，无法设置开机启动。");
            }

            using var key = Registry.CurrentUser.CreateSubKey(_runKeyPath, writable: true)
                            ?? throw new InvalidOperationException("无法打开或创建开机启动注册表项。");
            var commandLine = $"\"{executablePath}\" {AutoStartArgument}";
            key.SetValue(_valueName, commandLine, RegistryValueKind.String);
            _logger?.Info($"已开启开机启动：HKCU\\{_runKeyPath} → {commandLine}");
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: true);
            if (key?.GetValue(_valueName) is not null)
            {
                key.DeleteValue(_valueName, throwOnMissingValue: false);
            }

            _logger?.Info("已关闭开机启动并移除注册表启动项");
        }

        return Task.CompletedTask;
    }

    private string? ResolveExecutablePath() => _executablePathOverride ?? Environment.ProcessPath;

    private bool PointsToCurrentExecutable(string commandLine)
    {
        var executablePath = ResolveExecutablePath();
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        var trimmed = commandLine.Trim();
        string registeredPath;
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote < 0)
            {
                return false;
            }

            registeredPath = trimmed[1..endQuote];
        }
        else
        {
            var separator = trimmed.IndexOf(' ');
            registeredPath = separator >= 0 ? trimmed[..separator] : trimmed;
        }

        try
        {
            return string.Equals(
                Path.GetFullPath(registeredPath),
                Path.GetFullPath(executablePath),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return string.Equals(registeredPath, executablePath, StringComparison.OrdinalIgnoreCase);
        }
    }
}
