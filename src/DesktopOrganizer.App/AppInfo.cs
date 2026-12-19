using System.Reflection;

namespace DesktopOrganizer.App;

/// <summary>应用级常量与版本信息。</summary>
public static class AppInfo
{
    public const string DisplayName = "Desktop Organizer";

    public const string ReleasesUrl = "https://github.com/wz-intel-coding/DesktopOrganizer/releases";

    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "0.1.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
