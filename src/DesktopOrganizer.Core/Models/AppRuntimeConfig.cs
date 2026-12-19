namespace DesktopOrganizer.Core.Models;

/// <summary>运行时配置（持久化在 config.json）。</summary>
public sealed class AppRuntimeConfig
{
    public string LogLevel { get; set; } = "Information";

    public int LogRetentionDays { get; set; } = 7;

    public MainWindowPlacement? MainWindow { get; set; }
}

/// <summary>管理窗口位置与大小（DIP）。</summary>
public sealed class MainWindowPlacement
{
    public double Left { get; set; }

    public double Top { get; set; }

    public double Width { get; set; } = 960;

    public double Height { get; set; } = 640;

    public bool IsMaximized { get; set; }
}
