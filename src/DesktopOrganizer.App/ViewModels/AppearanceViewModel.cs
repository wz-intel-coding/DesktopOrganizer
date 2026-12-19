namespace DesktopOrganizer.App.ViewModels;

/// <summary>「外观设置」页占位 ViewModel（M3 实现）。</summary>
public sealed class AppearanceViewModel
{
    public string Title => "外观设置";

    public string Description => "主题与分组颜色设置。";

    public string PlaceholderNote =>
        "当前为 M1 基础框架占位页面；该模块将在 M3（桌面管理功能）里程碑实现。";

    public IReadOnlyList<string> PlannedFeatures { get; } =
    [
        "主题：深色（默认）/ 浅色 / 跟随系统",
        "分组标题栏 / 边框颜色：按分组单独设置",
        "小组件默认外观随主题统一"
    ];
}
