namespace DesktopOrganizer.App.ViewModels;

/// <summary>「小组件」页占位 ViewModel（M4 实现）。</summary>
public sealed class WidgetsViewModel
{
    public string Title => "小组件";

    public string Description => "数字时钟、模拟时钟与桌面日历，统一管理、自由摆放。";

    public string PlaceholderNote =>
        "当前为 M1 基础框架占位页面；该模块将在 M4（小组件功能）里程碑实现。";

    public IReadOnlyList<string> PlannedFeatures { get; } =
    [
        "数字时钟：时间、日期、星期、12 / 24 小时制、字体大小与颜色",
        "模拟时钟：传统表盘风格、尺寸调整",
        "桌面日历：月视图、当前日期高亮、月份切换、星期起始日设置",
        "统一管理：添加、拖动、调整尺寸、透明度、显隐、锁定与删除"
    ];
}
