using DesktopOrganizer.Infrastructure.Logging;

namespace Core.Tests;

public sealed class FileLoggerTests : IDisposable
{
    private readonly TempTestDirectory _temp = new();

    [Fact]
    public void Info_WritesToDailyLogFile()
    {
        var logDirectory = _temp.Combine("logs");
        var logger = new FileLogger(logDirectory, "Information", retentionDays: 7);

        logger.Info("应用启动成功");

        var logFile = Path.Combine(logDirectory, $"desktop-organizer-{DateTime.Now:yyyyMMdd}.log");
        Assert.True(File.Exists(logFile));
        var content = File.ReadAllText(logFile);
        Assert.Contains("[INFO] 应用启动成功", content);
    }

    [Fact]
    public void WarnAndError_IncludeLevelAndException()
    {
        var logDirectory = _temp.Combine("logs");
        var logger = new FileLogger(logDirectory, "Information", retentionDays: 7);

        logger.Warn("配置项非法");
        logger.Error("数据库初始化失败", new InvalidOperationException("磁盘已满"));

        var logFile = Path.Combine(logDirectory, $"desktop-organizer-{DateTime.Now:yyyyMMdd}.log");
        var content = File.ReadAllText(logFile);
        Assert.Contains("[WARN] 配置项非法", content);
        Assert.Contains("[ERROR] 数据库初始化失败", content);
        Assert.Contains("InvalidOperationException", content);
        Assert.Contains("磁盘已满", content);
    }

    [Fact]
    public void DebugAndTrace_FollowMinimumLevel()
    {
        var logDirectory = _temp.Combine("logs-debug");
        var debugLogger = new FileLogger(logDirectory, "Debug", retentionDays: 7);

        debugLogger.Trace("trace 不应写入");
        debugLogger.Debug("debug 应该写入");
        debugLogger.Info("info 应该写入");

        var logFile = Path.Combine(logDirectory, $"desktop-organizer-{DateTime.Now:yyyyMMdd}.log");
        var content = File.ReadAllText(logFile);
        Assert.DoesNotContain("trace 不应写入", content);
        Assert.Contains("[DEBUG] debug 应该写入", content);
        Assert.Contains("[INFO] info 应该写入", content);

        var traceDirectory = _temp.Combine("logs-trace");
        var traceLogger = new FileLogger(traceDirectory, "Trace", retentionDays: 7);
        traceLogger.Trace("trace 应该写入");
        var traceFile = Path.Combine(traceDirectory, $"desktop-organizer-{DateTime.Now:yyyyMMdd}.log");
        Assert.Contains("[TRACE] trace 应该写入", File.ReadAllText(traceFile));
    }

    [Fact]
    public void ParseLevel_Critical_MapsToErrorLevel()
    {
        Assert.Equal(FileLogger.ParseLevel("Error"), FileLogger.ParseLevel("Critical"));
    }

    [Fact]
    public void MinimumLevel_FiltersLowerLevelMessages()
    {
        var logDirectory = _temp.Combine("logs");
        var logger = new FileLogger(logDirectory, "Warning", retentionDays: 7);

        logger.Info("不应写入");
        logger.Warn("应该写入");

        var logFile = Path.Combine(logDirectory, $"desktop-organizer-{DateTime.Now:yyyyMMdd}.log");
        var content = File.ReadAllText(logFile);
        Assert.DoesNotContain("不应写入", content);
        Assert.Contains("[WARN] 应该写入", content);
    }

    [Fact]
    public void CleanupOldLogs_RemovesFilesOlderThanRetention()
    {
        var logDirectory = _temp.Combine("logs");
        Directory.CreateDirectory(logDirectory);
        var oldLog = Path.Combine(logDirectory, "desktop-organizer-20200101.log");
        var recentLog = Path.Combine(logDirectory, "desktop-organizer-20261218.log");
        File.WriteAllText(oldLog, "old");
        File.WriteAllText(recentLog, "recent");
        File.SetLastWriteTime(oldLog, DateTime.Now.AddDays(-10));
        File.SetLastWriteTime(recentLog, DateTime.Now);

        _ = new FileLogger(logDirectory, "Information", retentionDays: 7);

        Assert.False(File.Exists(oldLog));
        Assert.True(File.Exists(recentLog));
    }

    public void Dispose() => _temp.Dispose();
}
