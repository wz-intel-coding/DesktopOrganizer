using System.Text.Json;
using DesktopOrganizer.Core.Interfaces;

namespace DesktopOrganizer.Infrastructure.Configuration;

/// <summary>
/// 基于 cache/session.lock 文件的会话标记实现。
/// 启动时若发现残留标记，记录 LastSessionCrashed = true 并保存上次内容，随后写入当前会话标记。
/// </summary>
public sealed class FileSessionMarkerService : ISessionMarkerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _lockFilePath;

    public bool LastSessionCrashed { get; private set; }

    public string? PreviousSessionInfo { get; private set; }

    public FileSessionMarkerService(string lockFilePath)
    {
        if (string.IsNullOrWhiteSpace(lockFilePath))
        {
            throw new ArgumentException("会话标记文件路径不能为空。", nameof(lockFilePath));
        }

        _lockFilePath = lockFilePath;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var directory = Path.GetDirectoryName(_lockFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        LastSessionCrashed = false;
        PreviousSessionInfo = null;

        if (File.Exists(_lockFilePath))
        {
            LastSessionCrashed = true;
            try
            {
                PreviousSessionInfo = (await File.ReadAllTextAsync(_lockFilePath, cancellationToken)).Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                PreviousSessionInfo = null;
            }
        }

        var marker = new SessionMarker
        {
            ProcessId = Environment.ProcessId,
            StartedAt = DateTimeOffset.Now
        };
        var json = JsonSerializer.Serialize(marker, JsonOptions);
        await File.WriteAllTextAsync(_lockFilePath, json, cancellationToken);
    }

    public Task MarkCleanExitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (File.Exists(_lockFilePath))
            {
                File.Delete(_lockFilePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 删除失败不阻塞退出流程；下次启动会按异常退出处理并重新对账
        }

        return Task.CompletedTask;
    }

    private sealed class SessionMarker
    {
        public int ProcessId { get; set; }

        public DateTimeOffset StartedAt { get; set; }
    }
}
