using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Hosting;
using DesktopOrganizer.Widgets.Settings;

namespace DesktopOrganizer.Widgets.Management;

/// <summary>
/// M4 统一组件管理器：从 Widgets 表加载 / 恢复组件，创建 WidgetHost 窗口与具体组件实例，
/// 负责添加、删除、显示 / 隐藏、锁定、布局保存恢复与配置更新。
/// </summary>
public sealed class WidgetManager : IWidgetManager, IDisposable
{
    private readonly IWidgetRepository _repository;
    private readonly IAppSettingsService _settingsService;
    private readonly IMonitorService _monitorService;
    private readonly IReadOnlyDictionary<WidgetType, IWidgetFactory> _factories;
    private readonly IAppLogger? _logger;
    private readonly Dictionary<string, WidgetRuntime> _runtimes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SavedWidgetPlacement> _missingMonitorPlacements = new(StringComparer.Ordinal);
    private bool _layoutLocked;

    public event EventHandler? WidgetsChanged;

    public WidgetManager(
        IWidgetRepository repository,
        IAppSettingsService settingsService,
        IMonitorService monitorService,
        IEnumerable<IWidgetFactory> factories,
        IAppLogger? logger = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _logger = logger;
        var map = new Dictionary<WidgetType, IWidgetFactory>();
        foreach (var factory in factories ?? throw new ArgumentNullException(nameof(factories)))
        {
            map[factory.WidgetType] = factory;
        }

        _factories = map;
        _monitorService.MonitorsChanged += OnMonitorsChanged;
    }

    private void OnMonitorsChanged(object? sender, EventArgs e)
    {
        _ = HandleMonitorsChangedAsync();
    }

    /// <summary>
    /// M5.2 显示器变化处理：原显示器恢复时还原曾迁移的组件；所属显示器消失时迁移回主显示器可视区域（不丢失数据）；
    /// 越界 / DPI 变化后重新钳制并按相对坐标重新定位窗口。
    /// </summary>
    public async Task HandleMonitorsChangedAsync(CancellationToken cancellationToken = default)
    {
        var monitors = _monitorService.GetMonitors();
        if (monitors.Count == 0)
        {
            return;
        }

        var primary = monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? monitors[0];
        var changed = false;
        foreach (var runtime in _runtimes.Values.ToList())
        {
            var instance = runtime.Instance;
            var current = new PixelRect(instance.X, instance.Y, instance.Width, instance.Height);

            if (_missingMonitorPlacements.TryGetValue(instance.Id, out var saved))
            {
                var restoredMonitor = monitors.FirstOrDefault(monitor =>
                    string.Equals(monitor.MonitorId, saved.MonitorId, StringComparison.OrdinalIgnoreCase));
                if (restoredMonitor is not null)
                {
                    var restored = ClampWidgetBounds(restoredMonitor, saved.Bounds);
                    ApplyInstanceBounds(instance, restoredMonitor.MonitorId, restored);
                    _missingMonitorPlacements.Remove(instance.Id);
                    RunOnUiThread(() => runtime.Host.ApplyBoundsFromInstance(monitors));
                    await _repository.UpsertAsync(instance, cancellationToken);
                    changed = true;
                    _logger?.Info($"显示器已恢复，小组件还原至 {restoredMonitor.MonitorId} ({restored.X},{restored.Y})");
                    continue;
                }
            }

            var monitor = monitors.FirstOrDefault(item =>
                string.Equals(item.MonitorId, instance.MonitorId, StringComparison.OrdinalIgnoreCase));
            if (monitor is null)
            {
                _missingMonitorPlacements[instance.Id] = new SavedWidgetPlacement(instance.MonitorId, current);
                var migrated = ClampWidgetBounds(primary, current);
                ApplyInstanceBounds(instance, primary.MonitorId, migrated);
                RunOnUiThread(() => runtime.Host.ApplyBoundsFromInstance(monitors));
                await _repository.UpsertAsync(instance, cancellationToken);
                changed = true;
                _logger?.Warn($"显示器 {instance.MonitorId} 已断开，小组件已迁移至主显示器 ({migrated.X},{migrated.Y})");
                continue;
            }

            var clamped = ClampWidgetBounds(monitor, current);
            if (clamped != current)
            {
                ApplyInstanceBounds(instance, monitor.MonitorId, clamped);
                await _repository.UpsertAsync(instance, cancellationToken);
                changed = true;
                _logger?.Info($"小组件超出工作区，已钳制为 ({clamped.X},{clamped.Y}) {clamped.Width}×{clamped.Height}");
            }

            // DPI / 工作区变化后按最新显示器参数重新定位窗口
            RunOnUiThread(() => runtime.Host.ApplyBoundsFromInstance(monitors));
        }

        if (changed)
        {
            WidgetsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void ApplyInstanceBounds(WidgetInstance instance, string monitorId, PixelRect bounds)
    {
        instance.MonitorId = monitorId;
        instance.X = bounds.X;
        instance.Y = bounds.Y;
        instance.Width = bounds.Width;
        instance.Height = bounds.Height;
    }

    private static PixelRect ClampWidgetBounds(MonitorDescriptor monitor, PixelRect bounds)
    {
        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workWidth = Math.Max(1, monitor.WorkArea.Width);
        var workHeight = Math.Max(1, monitor.WorkArea.Height);
        var width = Math.Min(Math.Max(1, bounds.Width), workWidth);
        var height = Math.Min(Math.Max(1, bounds.Height), workHeight);
        var x = Math.Clamp(bounds.X, workLeft, workLeft + Math.Max(0, workWidth - width));
        var y = Math.Clamp(bounds.Y, workTop, workTop + Math.Max(0, workHeight - height));
        return new PixelRect(x, y, width, height);
    }

    private static void RunOnUiThread(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.Invoke(action);
    }

    private sealed record SavedWidgetPlacement(string MonitorId, PixelRect Bounds);

    public Task<IReadOnlyList<WidgetInstance>> GetWidgetsAsync(CancellationToken cancellationToken = default) =>
        _repository.GetAllAsync(cancellationToken);

    public async Task<IDesktopWidget> AddAsync(
        WidgetType widgetType,
        string monitorId,
        CancellationToken cancellationToken = default)
    {
        if (!_factories.TryGetValue(widgetType, out var factory))
        {
            throw new InvalidOperationException($"未知的小组件类型：{widgetType}");
        }

        var monitor = ResolveMonitor(monitorId);
        var scale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
        var (widthDip, heightDip) = GetDefaultSizeDip(widgetType);
        var width = Math.Min((int)Math.Round(widthDip * scale), Math.Max(1, monitor.WorkArea.Width));
        var height = Math.Min((int)Math.Round(heightDip * scale), Math.Max(1, monitor.WorkArea.Height));

        var existing = await _repository.GetAllAsync(cancellationToken);
        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var margin = (int)Math.Round(32 * scale);
        var gap = (int)Math.Round(16 * scale);
        // 从上到下堆叠寻找不与已有组件重叠的初始位置
        var x = workLeft + margin;
        var y = workTop + margin;
        var monitorWidgets = existing
            .Where(item => string.Equals(item.MonitorId, monitor.MonitorId, StringComparison.OrdinalIgnoreCase))
            .Select(item => new PixelRect(item.X, item.Y, item.Width, item.Height))
            .ToList();
        for (int attempt = 0; attempt < 32; attempt++)
        {
            var candidate = new PixelRect(x, y, width, height);
            var blocker = monitorWidgets
                .Where(rect => Intersects(candidate, rect))
                .OrderByDescending(rect => rect.Y + rect.Height)
                .FirstOrDefault();
            if (blocker == default)
            {
                break;
            }

            y = blocker.Y + blocker.Height + gap;
            if (y + height > workTop + monitor.WorkArea.Height)
            {
                y = workTop + margin;
                x += width + gap;
                if (x + width > workLeft + monitor.WorkArea.Width)
                {
                    x = workLeft + margin;
                    break;
                }
            }
        }

        x = Math.Min(x, workLeft + Math.Max(0, monitor.WorkArea.Width - width));
        y = Math.Min(y, workTop + Math.Max(0, monitor.WorkArea.Height - height));

        var instance = new WidgetInstance
        {
            Id = Guid.NewGuid().ToString("N"),
            WidgetType = widgetType,
            MonitorId = monitor.MonitorId,
            X = x,
            Y = y,
            Width = width,
            Height = height,
            IsVisible = true,
            IsLocked = false,
            SettingsJson = CreateDefaultSettingsJson(widgetType)
        };
        await _repository.UpsertAsync(instance, cancellationToken);

        var runtime = CreateRuntime(instance, factory);

        // 显式添加组件：确保全局组件可见开关为 true 并显示新组件
        var preferences = await _settingsService.LoadAsync(cancellationToken);
        if (!preferences.WidgetsVisible)
        {
            preferences.WidgetsVisible = true;
            await _settingsService.SaveAsync(preferences, cancellationToken);
        }

        runtime.Widget.Show();
        _logger?.Info($"添加小组件：{runtime.Widget.Name}（{instance.Id}）");
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
        return runtime.Widget;
    }

    public async Task RemoveAsync(string widgetId, CancellationToken cancellationToken = default)
    {
        if (_runtimes.Remove(widgetId, out var runtime))
        {
            try
            {
                runtime.Widget.Dispose();
            }
            catch (Exception ex)
            {
                _logger?.Warn($"释放小组件失败：{ex.Message}");
            }
        }

        await _repository.DeleteAsync(widgetId, cancellationToken);
        _logger?.Info($"删除小组件：{widgetId}");
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetVisibleAsync(string widgetId, bool visible, CancellationToken cancellationToken = default)
    {
        var runtime = await EnsureRuntimeAsync(widgetId, cancellationToken);
        if (runtime is null)
        {
            return;
        }

        runtime.Instance.IsVisible = visible;
        if (visible)
        {
            runtime.Widget.Show();
        }
        else
        {
            runtime.Widget.Hide();
        }

        await _repository.UpsertAsync(runtime.Instance, cancellationToken);
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetLockedAsync(string widgetId, bool locked, CancellationToken cancellationToken = default)
    {
        var runtime = await EnsureRuntimeAsync(widgetId, cancellationToken);
        if (runtime is null)
        {
            return;
        }

        runtime.Instance.IsLocked = locked;
        runtime.Host.SetPositionLocked(locked || _layoutLocked);
        await _repository.UpsertAsync(runtime.Instance, cancellationToken);
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ShowAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var runtime in _runtimes.Values)
        {
            runtime.Instance.IsVisible = true;
            runtime.Widget.Show();
            await _repository.UpsertAsync(runtime.Instance, cancellationToken);
        }

        await SetWidgetsVisibleSettingAsync(visible: true, cancellationToken);
        _logger?.Info("已显示全部桌面组件");
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task HideAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var runtime in _runtimes.Values)
        {
            runtime.Instance.IsVisible = false;
            runtime.Widget.Hide();
            await _repository.UpsertAsync(runtime.Instance, cancellationToken);
        }

        await SetWidgetsVisibleSettingAsync(visible: false, cancellationToken);
        _logger?.Info("已隐藏全部桌面组件");
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SaveLayoutAsync(CancellationToken cancellationToken = default)
    {
        foreach (var runtime in _runtimes.Values)
        {
            runtime.Widget.SaveSettings();
            await _repository.UpsertAsync(runtime.Instance, cancellationToken);
        }
    }

    public async Task RestoreLayoutAsync(CancellationToken cancellationToken = default)
    {
        foreach (var runtime in _runtimes.Values)
        {
            try
            {
                runtime.Widget.Dispose();
            }
            catch (Exception)
            {
                // 忽略释放异常
            }
        }

        _runtimes.Clear();
        var preferences = await _settingsService.LoadAsync(cancellationToken);
        var instances = await _repository.GetAllAsync(cancellationToken);
        foreach (var instance in instances)
        {
            if (!_factories.ContainsKey(instance.WidgetType))
            {
                _logger?.Warn($"跳过未知类型的小组件：{instance.WidgetType}");
                continue;
            }

            try
            {
                var runtime = CreateRuntime(instance);
                if (preferences.WidgetsVisible && instance.IsVisible)
                {
                    runtime.Widget.Show();
                }
            }
            catch (Exception ex)
            {
                _logger?.Error($"恢复小组件失败（{instance.Id}）：{ex.Message}", ex);
            }
        }

        _logger?.Info($"已恢复 {_runtimes.Count} 个桌面小组件");
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>关闭所有组件窗口并释放运行时资源（应用退出时调用）。</summary>
    public void Dispose()
    {
        _monitorService.MonitorsChanged -= OnMonitorsChanged;
        foreach (var runtime in _runtimes.Values)
        {
            try
            {
                runtime.Widget.Dispose();
            }
            catch (Exception)
            {
                // 释放失败忽略
            }
        }

        _runtimes.Clear();
    }

    /// <summary>更新指定组件配置并即时应用（M4.5）。</summary>
    public async Task UpdateSettingsAsync(
        string widgetId,
        WidgetSettingsBase settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var runtime = await EnsureRuntimeAsync(widgetId, cancellationToken);
        if (runtime is null)
        {
            throw new InvalidOperationException($"小组件不存在：{widgetId}");
        }

        runtime.Instance.SettingsJson = WidgetSettingsCodec.Serialize(settings);
        if (runtime.Widget is IWidgetHosted hosted)
        {
            hosted.ApplySettings(settings);
        }

        await _repository.UpsertAsync(runtime.Instance, cancellationToken);
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>全局「锁定桌面布局」开关：锁定所有组件的位置 / 尺寸（与单个组件 IsLocked 独立，开启时等效全部锁定）。</summary>
    public void SetGlobalLayoutLocked(bool locked)
    {
        _layoutLocked = locked;
        foreach (var runtime in _runtimes.Values)
        {
            runtime.Host.SetPositionLocked(runtime.Instance.IsLocked || locked);
        }
    }

    private async Task<WidgetRuntime?> EnsureRuntimeAsync(string widgetId, CancellationToken cancellationToken)
    {
        if (_runtimes.TryGetValue(widgetId, out var runtime))
        {
            return runtime;
        }

        var instance = await _repository.GetByIdAsync(widgetId, cancellationToken);
        if (instance is null || !_factories.TryGetValue(instance.WidgetType, out var factory))
        {
            return null;
        }

        return CreateRuntime(instance, factory);
    }

    private WidgetRuntime CreateRuntime(WidgetInstance instance, IWidgetFactory? factory = null)
    {
        if (factory is null)
        {
            if (!_factories.TryGetValue(instance.WidgetType, out var resolved))
            {
                throw new InvalidOperationException($"未知的小组件类型：{instance.WidgetType}");
            }

            factory = resolved;
        }

        var widget = factory.Create(instance);
        widget.Initialize();
        if (widget is not IWidgetHosted hosted)
        {
            throw new InvalidOperationException("小组件实现必须提供可承载的视图。");
        }

        var host = new WidgetHost(instance, hosted.RootView, _monitorService, OnWidgetBoundsChanged);
        host.SetPositionLocked(instance.IsLocked || _layoutLocked);
        hosted.AttachHost(host);
        var runtime = new WidgetRuntime(instance, widget, host);
        _runtimes[instance.Id] = runtime;
        return runtime;
    }

    private void OnWidgetBoundsChanged(WidgetInstance instance)
    {
        _ = PersistBoundsAsync(instance);
    }

    private async Task PersistBoundsAsync(WidgetInstance instance)
    {
        try
        {
            await _repository.UpsertAsync(instance);
            WidgetsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger?.Error("保存小组件位置 / 尺寸失败", ex);
        }
    }

    private async Task SetWidgetsVisibleSettingAsync(bool visible, CancellationToken cancellationToken)
    {
        var preferences = await _settingsService.LoadAsync(cancellationToken);
        if (preferences.WidgetsVisible == visible)
        {
            return;
        }

        preferences.WidgetsVisible = visible;
        await _settingsService.SaveAsync(preferences, cancellationToken);
    }

    private MonitorDescriptor ResolveMonitor(string monitorId)
    {
        var monitors = _monitorService.GetMonitors();
        return monitors.FirstOrDefault(monitor =>
                   string.Equals(monitor.MonitorId, monitorId, StringComparison.OrdinalIgnoreCase))
               ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary)
               ?? monitors[0];
    }

    private static bool Intersects(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width &&
        a.X + a.Width > b.X &&
        a.Y < b.Y + b.Height &&
        a.Y + a.Height > b.Y;

    private static (int WidthDip, int HeightDip) GetDefaultSizeDip(WidgetType widgetType) => widgetType switch
    {
        WidgetType.DigitalClock => (320, 120),
        WidgetType.AnalogClock => (220, 220),
        WidgetType.Calendar => (320, 320),
        _ => (320, 200)
    };

    private static string CreateDefaultSettingsJson(WidgetType widgetType)
    {
        WidgetSettingsBase settings = widgetType switch
        {
            WidgetType.DigitalClock => new DigitalClockSettings(),
            WidgetType.AnalogClock => new AnalogClockSettings(),
            WidgetType.Calendar => new CalendarSettings(),
            _ => new DigitalClockSettings()
        };
        return WidgetSettingsCodec.Serialize(settings);
    }

    private sealed record WidgetRuntime(WidgetInstance Instance, IDesktopWidget Widget, WidgetHost Host);
}
