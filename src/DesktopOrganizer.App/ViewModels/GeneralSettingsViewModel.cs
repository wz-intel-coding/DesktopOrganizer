using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopOrganizer.Core.Interfaces;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>「通用设置」页 ViewModel：版本信息、开机启动开关（M5.1）、语言与退出软件。</summary>
public partial class GeneralSettingsViewModel : ObservableObject
{
    private readonly IAutoStartService _autoStartService;
    private readonly IAppSettingsService _settingsService;
    private readonly Action _requestExit;
    private readonly IAppLogger? _logger;

    public string Title => "通用设置";

    public string Description => "软件信息、后台运行与基础设置。";

    public string VersionText => $"v{AppInfo.Version}";

    public string VersionNote => "桌面整理与桌面小组件正式版本。";

    public string LanguageText => "简体中文";

    public string LanguageNote => "V1 仅支持简体中文，语言配置项已保留。";

    public string BackgroundRunNote =>
        "关闭主管理窗口后软件不会退出，将继续在系统托盘中后台运行；只有点击「退出软件」才会真正关闭进程。";

    public string AutoStartNote =>
        "随 Windows 登录自动在后台启动并驻留系统托盘（写入当前用户启动项，无需管理员权限）。";

    [ObservableProperty]
    private bool _autoStartEnabled;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public string AutoStartStatusText => AutoStartEnabled ? "已开启" : "未开启";

    public string AutoStartToggleText => AutoStartEnabled ? "关闭开机启动" : "开启开机启动";

    public GeneralSettingsViewModel(
        IAutoStartService autoStartService,
        IAppSettingsService settingsService,
        Action requestExit,
        IAppLogger? logger = null)
    {
        _autoStartService = autoStartService ?? throw new ArgumentNullException(nameof(autoStartService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _requestExit = requestExit ?? throw new ArgumentNullException(nameof(requestExit));
        _logger = logger;
    }

    partial void OnAutoStartEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(AutoStartStatusText));
        OnPropertyChanged(nameof(AutoStartToggleText));
    }

    /// <summary>以注册表实际状态为准刷新开机启动开关，并同步 AppSettings.autoStart。</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var actual = await _autoStartService.IsEnabledAsync();
            var preferences = await _settingsService.LoadAsync();
            if (preferences.AutoStart != actual)
            {
                preferences.AutoStart = actual;
                await _settingsService.SaveAsync(preferences);
            }

            AutoStartEnabled = actual;
            StatusMessage = string.Empty;
        }
        catch (Exception ex)
        {
            _logger?.Warn($"刷新开机启动状态失败：{ex.Message}");
            StatusMessage = $"读取开机启动状态失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ToggleAutoStartAsync()
    {
        try
        {
            var target = !AutoStartEnabled;
            await _autoStartService.SetEnabledAsync(target);
            var actual = await _autoStartService.IsEnabledAsync();
            var preferences = await _settingsService.LoadAsync();
            preferences.AutoStart = actual;
            await _settingsService.SaveAsync(preferences);
            AutoStartEnabled = actual;
            StatusMessage = actual == target
                ? string.Empty
                : "开机启动状态与预期不一致，请检查当前用户注册表权限。";
        }
        catch (Exception ex)
        {
            _logger?.Warn($"切换开机启动失败：{ex.Message}");
            StatusMessage = $"设置开机启动失败：{ex.Message}";
            try
            {
                AutoStartEnabled = await _autoStartService.IsEnabledAsync();
            }
            catch (Exception)
            {
                // 忽略刷新失败
            }
        }
    }

    [RelayCommand]
    private void Exit()
    {
        _requestExit();
    }
}
