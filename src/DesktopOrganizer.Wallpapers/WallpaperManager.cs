using System.Text.Json;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Wallpapers.Abstractions;
using DesktopOrganizer.Wallpapers.Ddw;
using DesktopOrganizer.Wallpapers.WallpaperEngine;

namespace DesktopOrganizer.Wallpapers;

/// <summary>
/// M6 壁纸管理器：聚合 DDW 动态壁纸与 Wallpaper Engine 本地资源，
/// 负责导入 / 应用 / 删除、当前壁纸状态持久化，以及 DDW 按系统时间的自动切换定时器。
/// </summary>
public sealed class WallpaperManager : IDisposable
{
    private static readonly JsonSerializerOptions StateJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly DdwWallpaperProvider _ddwProvider;
    private readonly WallpaperEngineProvider _wallpaperEngineProvider;
    private readonly string _statePath;
    private readonly IAppLogger? _logger;
    private readonly object _sync = new();
    private Timer? _ddwTimer;
    private WallpaperItem? _activeItem;
    private string? _activeDdwSelectionText;
    private bool _disposed;

    public WallpaperManager(
        DdwWallpaperProvider ddwProvider,
        WallpaperEngineProvider wallpaperEngineProvider,
        string statePath,
        IAppLogger? logger = null)
    {
        _ddwProvider = ddwProvider ?? throw new ArgumentNullException(nameof(ddwProvider));
        _wallpaperEngineProvider = wallpaperEngineProvider ?? throw new ArgumentNullException(nameof(wallpaperEngineProvider));
        if (string.IsNullOrWhiteSpace(statePath))
        {
            throw new ArgumentException("壁纸状态文件路径不能为空。", nameof(statePath));
        }

        _statePath = statePath;
        _logger = logger;
    }

    public WallpaperItem? ActiveItem
    {
        get
        {
            lock (_sync)
            {
                return _activeItem;
            }
        }
    }

    public string? ActiveDdwSelectionText
    {
        get
        {
            lock (_sync)
            {
                return _activeDdwSelectionText;
            }
        }
    }

    /// <summary>当前壁纸或 DDW 定时切换状态变化时触发（可能在后台线程触发）。</summary>
    public event EventHandler? StateChanged;

    public async Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var ddwItems = await _ddwProvider.ScanAsync(cancellationToken);
        var engineItems = await _wallpaperEngineProvider.ScanAsync(cancellationToken);
        return ddwItems.Concat(engineItems).ToList();
    }

    public async Task<WallpaperItem> ImportDdwAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        var item = await _ddwProvider.ImportAsync(sourcePath, cancellationToken);
        StateChanged?.Invoke(this, EventArgs.Empty);
        return item;
    }

    public async Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Source == WallpaperSource.Ddw)
        {
            var selection = await _ddwProvider.ApplyAtAsync(item, DateTime.Now, cancellationToken);
            lock (_sync)
            {
                _activeItem = item;
                _activeDdwSelectionText = FormatSelection(selection);
                ScheduleDdwTimerLocked(selection.NextTransitionLocal);
            }

            await SaveStateAsync(item, cancellationToken);
            _logger?.Info($"已应用壁纸：{item.Name}（{FormatSelection(selection)}）");
        }
        else
        {
            await _wallpaperEngineProvider.ApplyAsync(item, cancellationToken);
            lock (_sync)
            {
                StopDdwTimerLocked();
                _activeItem = item;
                _activeDdwSelectionText = null;
            }

            await SaveStateAsync(item, cancellationToken);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveDdwAsync(WallpaperItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Source != WallpaperSource.Ddw)
        {
            throw new ArgumentException("只能删除已导入的 DDW 主题。", nameof(item));
        }

        bool wasActive;
        lock (_sync)
        {
            wasActive = _activeItem is not null &&
                        _activeItem.Source == WallpaperSource.Ddw &&
                        string.Equals(_activeItem.Id, item.Id, StringComparison.OrdinalIgnoreCase);
        }

        await _ddwProvider.RemoveAsync(item, cancellationToken);
        if (wasActive)
        {
            lock (_sync)
            {
                StopDdwTimerLocked();
                _activeItem = null;
                _activeDdwSelectionText = null;
            }

            await ClearStateAsync(cancellationToken);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 启动时恢复上次激活的 DDW 动态壁纸：重新按当前时间设置图片并安排下一次自动切换。
    /// Wallpaper Engine 壁纸不自动重新拉起外部程序，仅在界面中由用户手动应用。
    /// </summary>
    public async Task RestoreActiveAsync(CancellationToken cancellationToken = default)
    {
        var state = await LoadStateAsync(cancellationToken);
        if (state is null || !string.Equals(state.Source, nameof(WallpaperSource.Ddw), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            var ddwItems = await _ddwProvider.ScanAsync(cancellationToken);
            var item = ddwItems.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, state.Id, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                await ClearStateAsync(cancellationToken);
                return;
            }

            var selection = await _ddwProvider.ApplyAtAsync(item, DateTime.Now, cancellationToken);
            lock (_sync)
            {
                _activeItem = item;
                _activeDdwSelectionText = FormatSelection(selection);
                ScheduleDdwTimerLocked(selection.NextTransitionLocal);
            }

            _logger?.Info($"已恢复 DDW 动态壁纸：{item.Name}（{FormatSelection(selection)}）");
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            _logger?.Error("恢复 DDW 动态壁纸失败", ex);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _ddwTimer?.Dispose();
            _ddwTimer = null;
            StateChanged = null;
        }
    }

    private static string FormatSelection(DdwSelection selection) =>
        $"{DdwTimeSelector.GetPeriodDisplayName(selection.Period)} · 第 {selection.SlotIndex + 1}/{selection.SlotCount} 张 · 下次切换 {selection.NextTransitionLocal:HH:mm}";

    private void ScheduleDdwTimerLocked(DateTime nextTransitionLocal)
    {
        _ddwTimer?.Dispose();
        _ddwTimer = null;
        if (_disposed)
        {
            return;
        }

        var delay = nextTransitionLocal - DateTime.Now;
        if (delay < TimeSpan.FromSeconds(1))
        {
            delay = TimeSpan.FromSeconds(1);
        }
        else if (delay > TimeSpan.FromDays(2))
        {
            delay = TimeSpan.FromDays(2);
        }

        _ddwTimer = new Timer(_ => _ = OnDdwTimerAsync(), null, delay, Timeout.InfiniteTimeSpan);
    }

    private void StopDdwTimerLocked()
    {
        _ddwTimer?.Dispose();
        _ddwTimer = null;
    }

    private async Task OnDdwTimerAsync()
    {
        WallpaperItem? item;
        lock (_sync)
        {
            if (_disposed || _activeItem is null || _activeItem.Source != WallpaperSource.Ddw)
            {
                return;
            }

            item = _activeItem;
        }

        try
        {
            var selection = await _ddwProvider.ApplyAtAsync(item, DateTime.Now, CancellationToken.None);
            lock (_sync)
            {
                if (_disposed || _activeItem is null || _activeItem.Source != WallpaperSource.Ddw ||
                    !string.Equals(_activeItem.Id, item.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                _activeDdwSelectionText = FormatSelection(selection);
                ScheduleDdwTimerLocked(selection.NextTransitionLocal);
            }

            _logger?.Info($"DDW 壁纸定时切换：{item.Name}（{FormatSelection(selection)}）");
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger?.Error("DDW 壁纸定时切换失败", ex);
            lock (_sync)
            {
                if (!_disposed && _activeItem is not null && _activeItem.Source == WallpaperSource.Ddw)
                {
                    ScheduleDdwTimerLocked(DateTime.Now.AddMinutes(5));
                }
            }
        }
    }

    private async Task SaveStateAsync(WallpaperItem item, CancellationToken cancellationToken)
    {
        try
        {
            var directory = Path.GetDirectoryName(_statePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var state = new WallpaperState(item.Source.ToString(), item.Id);
            var json = JsonSerializer.Serialize(state, StateJsonOptions);
            var tempPath = _statePath + ".tmp";
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _statePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Warn($"保存壁纸状态失败：{ex.Message}");
        }
    }

    private async Task<WallpaperState?> LoadStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_statePath))
            {
                return null;
            }

            var json = await File.ReadAllTextAsync(_statePath, cancellationToken);
            return JsonSerializer.Deserialize<WallpaperState>(json, StateJsonOptions);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger?.Warn($"读取壁纸状态失败：{ex.Message}");
            return null;
        }
    }

    private async Task ClearStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (File.Exists(_statePath))
            {
                File.Delete(_statePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.Warn($"清除壁纸状态失败：{ex.Message}");
        }

        await Task.CompletedTask;
    }

    private sealed record WallpaperState(string Source, string Id);
}
