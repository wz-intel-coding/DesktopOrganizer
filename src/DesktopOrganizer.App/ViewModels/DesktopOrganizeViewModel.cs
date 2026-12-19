namespace DesktopOrganizer.App.ViewModels;

/// <summary>「桌面整理」页占位 ViewModel（M2 / M3 实现）。</summary>
public sealed class DesktopOrganizeViewModel
{
    public string Title => "桌面整理";

    public string Description => "桌面分组、图标管理、拖拽排序与自动分类。";

    public string PlaceholderNote =>
        "当前为 M1 基础框架占位页面；该模块将在 M2（Windows 桌面集成）与 M3（桌面管理功能）里程碑实现。";

    public IReadOnlyList<string> PlannedFeatures { get; } =
    [
        "桌面分组：创建 / 改名 / 删除 / 移动 / 调整大小 / 折叠展开 / 锁定",
        "图标管理：拖入分组、组内排序、拖拽归类与原生桌面文件操作",
        "自动整理：按分类规则生成预览，确认后归类且不移动源文件",
        "显示与外观：分组背景颜色、透明度、一键隐藏 / 显示全部分组"
    ];
}
