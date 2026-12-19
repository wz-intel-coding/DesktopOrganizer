namespace DesktopOrganizer.Core.Interfaces;

/// <summary>系统托盘图标与右键菜单（菜单项与原方案一致）。</summary>
public interface ITrayService : IDisposable
{
    void Initialize();

    /// <summary>同步「锁定桌面布局」菜单项的勾选状态。</summary>
    void SetLayoutLocked(bool locked);

    event EventHandler? OpenCenterRequested;

    event EventHandler? ShowAllWidgetsRequested;

    event EventHandler? HideAllWidgetsRequested;

    event EventHandler? ToggleLayoutLockedRequested;

    event EventHandler? SettingsRequested;

    event EventHandler? CheckUpdateRequested;

    event EventHandler? ExitRequested;
}
