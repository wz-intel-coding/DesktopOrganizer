using CommunityToolkit.Mvvm.ComponentModel;

namespace DesktopOrganizer.App.ViewModels;

/// <summary>主管理窗口 ViewModel：左侧导航与右侧当前页面。</summary>
public partial class MainViewModel : ObservableObject
{
    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    public object CurrentPage => SelectedItem.Page;

    public string VersionText => $"v{AppInfo.Version} · M6 壁纸扩展";

    [ObservableProperty]
    private NavigationItem _selectedItem;

    public MainViewModel(
        DesktopOrganizeViewModel desktopOrganize,
        WidgetsViewModel widgets,
        WallpapersViewModel wallpapers,
        AppearanceViewModel appearance,
        GeneralSettingsViewModel generalSettings)
    {
        NavigationItems =
        [
            new NavigationItem("桌面整理", desktopOrganize),
            new NavigationItem("小组件", widgets),
            new NavigationItem("壁纸", wallpapers),
            new NavigationItem("外观设置", appearance),
            new NavigationItem("通用设置", generalSettings)
        ];
        _selectedItem = NavigationItems[0];
    }

    partial void OnSelectedItemChanged(NavigationItem value)
    {
        OnPropertyChanged(nameof(CurrentPage));
    }

    /// <summary>打开管理中心并切换到「通用设置」页。</summary>
    public void NavigateToGeneralSettings()
    {
        SelectedItem = NavigationItems.First(item => item.Page is GeneralSettingsViewModel);
    }
}
