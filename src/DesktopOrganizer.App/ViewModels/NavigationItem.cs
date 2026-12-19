namespace DesktopOrganizer.App.ViewModels;

/// <summary>左侧导航项：标题 + 对应页面 ViewModel。</summary>
public sealed record NavigationItem(string Title, object Page);
