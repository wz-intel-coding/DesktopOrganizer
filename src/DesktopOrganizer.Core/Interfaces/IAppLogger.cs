namespace DesktopOrganizer.Core.Interfaces;

/// <summary>文件日志。</summary>
public interface IAppLogger
{
    void Trace(string message);

    void Debug(string message);

    void Info(string message);

    void Warn(string message);

    void Error(string message, Exception? exception = null);
}
