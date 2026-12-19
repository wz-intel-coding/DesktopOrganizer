using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>「通用设置」页 ViewModel：M1 展示版本信息、占位设置与退出软件入口。</summary>
public partial class GeneralSettingsViewModel : ObservableObject
{
    private readonly Action _requestExit;

    public string Title => "通用设置";

    public string Description => "软件信息、后台运行与基础设置。";

    public string VersionText => $"v{AppInfo.Version}";

    public string VersionNote => "当前为 M1 项目基础框架版本，后续里程碑将逐步实现完整功能。";

    public string AutoStartStatusText => "暂未开放";

    public string AutoStartNote => "开机启动功能将在 M5（完善和发布）里程碑提供。";

    public string LanguageText => "简体中文";

    public string LanguageNote => "V1 仅支持简体中文，语言配置项已保留。";

    public string BackgroundRunNote =>
        "关闭主管理窗口后软件不会退出，将继续在系统托盘中后台运行；只有点击「退出软件」才会真正关闭进程。";

    public GeneralSettingsViewModel(Action requestExit)
    {
        _requestExit = requestExit;
    }

    [RelayCommand]
    private void Exit()
    {
        _requestExit();
    }
}
