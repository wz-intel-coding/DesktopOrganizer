using DesktopOrganizer.Core.Interfaces;

namespace Core.Tests;

internal sealed class TempTestDirectory : IDisposable
{
    public string Path { get; }

    public TempTestDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "DesktopOrganizerTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Combine(params string[] parts)
    {
        var all = new string[parts.Length + 1];
        all[0] = Path;
        Array.Copy(parts, 0, all, 1, parts.Length);
        return System.IO.Path.Combine(all);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (Exception)
        {
            // 测试临时目录清理失败忽略
        }
    }
}

internal sealed class FakeLogger : IAppLogger
{
    public List<string> Traces { get; } = [];

    public List<string> Debugs { get; } = [];

    public List<string> Infos { get; } = [];

    public List<string> Warnings { get; } = [];

    public List<(string Message, Exception? Exception)> Errors { get; } = [];

    public void Trace(string message) => Traces.Add(message);

    public void Debug(string message) => Debugs.Add(message);

    public void Info(string message) => Infos.Add(message);

    public void Warn(string message) => Warnings.Add(message);

    public void Error(string message, Exception? exception = null) => Errors.Add((message, exception));
}
