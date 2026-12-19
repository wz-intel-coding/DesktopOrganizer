using System.Windows;
using System.Windows.Media;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Hosting;
using DesktopOrganizer.Widgets.Settings;

namespace DesktopOrganizer.Widgets;

/// <summary>WidgetManager 与具体组件之间的内部协作契约。</summary>
internal interface IWidgetHosted
{
    FrameworkElement RootView { get; }

    void AttachHost(WidgetHost host);

    void ApplySettings(WidgetSettingsBase settings);
}

/// <summary>小组件基类：统一实现 IDesktopWidget 生命周期（Initialize → Show / Hide → SaveSettings → Dispose）。</summary>
public abstract class DesktopWidgetBase : IDesktopWidget, IWidgetHosted
{
    protected DesktopWidgetBase(WidgetInstance instance, IAppLogger? logger = null)
    {
        Instance = instance ?? throw new ArgumentNullException(nameof(instance));
        Logger = logger;
    }

    protected WidgetInstance Instance { get; }

    protected IAppLogger? Logger { get; }

    protected WidgetHost? Host { get; private set; }

    protected WidgetSettingsBase Settings { get; set; } = null!;

    public string Id => Instance.Id;

    public abstract string Name { get; }

    public FrameworkElement RootView { get; protected set; } = null!;

    public void Initialize()
    {
        Settings = ParseSettings(Instance.SettingsJson);
        RootView = BuildView();
        ApplySettingsCore();
    }

    public void Show()
    {
        Host?.Show();
        OnShown();
    }

    public void Hide()
    {
        OnHidden();
        Host?.Hide();
    }

    public void SaveSettings()
    {
        if (Settings is not null)
        {
            Instance.SettingsJson = WidgetSettingsCodec.Serialize(Settings);
        }
    }

    public void Dispose()
    {
        OnDisposed();
        Host?.Dispose();
    }

    public void AttachHost(WidgetHost host)
    {
        Host = host;
        host.ApplyBackgroundOpacity(Settings.BackgroundOpacity);
    }

    public void ApplySettings(WidgetSettingsBase settings)
    {
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        ApplySettingsCore();
        Host?.ApplyBackgroundOpacity(settings.BackgroundOpacity);
    }

    protected abstract WidgetSettingsBase ParseSettings(string? json);

    protected abstract FrameworkElement BuildView();

    protected abstract void ApplySettingsCore();

    protected virtual void OnShown()
    {
    }

    protected virtual void OnHidden()
    {
    }

    protected virtual void OnDisposed()
    {
    }

    protected static SolidColorBrush ParseBrush(string? hex, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var value = hex.StartsWith('#') ? hex : "#" + hex;
                var color = (Color)ColorConverter.ConvertFromString(value);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }
        catch (Exception)
        {
            // 非法颜色回退
        }

        var fallbackBrush = new SolidColorBrush(fallback);
        fallbackBrush.Freeze();
        return fallbackBrush;
    }
}
