using System.Globalization;
using System.Text;
using DesktopOrganizer.Core.Interfaces;

namespace DesktopOrganizer.Infrastructure.Logging;

/// <summary>
/// 简单文件日志：写入 logs 目录，按天滚动，按保留天数清理旧文件。
/// 日志写入失败不会影响主程序运行。
/// </summary>
public sealed class FileLogger : IAppLogger
{
    private const int TraceLevel = 0;
    private const int DebugLevel = 1;
    private const int InformationLevel = 2;
    private const int WarningLevel = 3;
    private const int ErrorLevel = 4;

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _sync = new();
    private readonly string _logDirectory;
    private readonly int _minimumLevel;
    private readonly int _retentionDays;
    private DateTime _lastCleanupDate;

    public FileLogger(string logDirectory, string? minimumLevel, int retentionDays)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            throw new ArgumentException("日志目录不能为空。", nameof(logDirectory));
        }

        _logDirectory = logDirectory;
        _minimumLevel = ParseLevel(minimumLevel);
        _retentionDays = retentionDays < 1 ? 7 : retentionDays;
        Directory.CreateDirectory(_logDirectory);
        _lastCleanupDate = DateTime.Today;
        CleanupOldLogs(DateTime.Today);
    }

    public void Trace(string message) => Write(TraceLevel, "TRACE", message, exception: null);

    public void Debug(string message) => Write(DebugLevel, "DEBUG", message, exception: null);

    public void Info(string message) => Write(InformationLevel, "INFO", message, exception: null);

    public void Warn(string message) => Write(WarningLevel, "WARN", message, exception: null);

    public void Error(string message, Exception? exception = null) => Write(ErrorLevel, "ERROR", message, exception);

    /// <summary>把日志级别名称解析为内部级别；未知值回退 Information。</summary>
    public static int ParseLevel(string? level) =>
        level?.Trim().ToLowerInvariant() switch
        {
            "trace" => TraceLevel,
            "debug" => DebugLevel,
            "information" or "info" => InformationLevel,
            "warning" or "warn" => WarningLevel,
            "error" or "critical" => ErrorLevel,
            _ => InformationLevel
        };

    private void Write(int level, string levelText, string message, Exception? exception)
    {
        if (level < _minimumLevel)
        {
            return;
        }

        lock (_sync)
        {
            try
            {
                var now = DateTime.Now;
                if (now.Date != _lastCleanupDate)
                {
                    _lastCleanupDate = now.Date;
                    CleanupOldLogs(now.Date);
                }

                Directory.CreateDirectory(_logDirectory);
                var builder = new StringBuilder();
                builder.Append('[')
                    .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                    .Append("] [")
                    .Append(levelText)
                    .Append("] ")
                    .Append(message);
                if (exception is not null)
                {
                    builder.AppendLine();
                    builder.Append(exception);
                }

                builder.AppendLine();
                File.AppendAllText(GetLogFilePath(now), builder.ToString(), Utf8NoBom);
            }
            catch (Exception)
            {
                // 日志写入失败不得影响主程序运行
            }
        }
    }

    private string GetLogFilePath(DateTime date) =>
        Path.Combine(_logDirectory, $"desktop-organizer-{date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");

    private void CleanupOldLogs(DateTime today)
    {
        try
        {
            if (!Directory.Exists(_logDirectory))
            {
                return;
            }

            var cutoffDate = today.AddDays(-_retentionDays);
            foreach (var filePath in Directory.EnumerateFiles(_logDirectory, "desktop-organizer-*.log"))
            {
                try
                {
                    if (File.GetLastWriteTime(filePath).Date < cutoffDate)
                    {
                        File.Delete(filePath);
                    }
                }
                catch (Exception)
                {
                    // 单个日志文件清理失败忽略
                }
            }
        }
        catch (Exception)
        {
            // 清理失败忽略
        }
    }
}
