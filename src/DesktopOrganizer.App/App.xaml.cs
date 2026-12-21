using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using DesktopOrganizer.App.Services;
using DesktopOrganizer.App.ViewModels;
using DesktopOrganizer.App.Views;
using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;
using DesktopOrganizer.Desktop.DesktopHost;
using DesktopOrganizer.Desktop.DesktopItems;
using DesktopOrganizer.Desktop.ShellIntegration;
using DesktopOrganizer.Infrastructure.Configuration;
using DesktopOrganizer.Infrastructure.Database;
using DesktopOrganizer.Infrastructure.Logging;
using DesktopOrganizer.Infrastructure.Windows;
using DesktopOrganizer.Wallpapers;
using DesktopOrganizer.Wallpapers.Ddw;
using DesktopOrganizer.Wallpapers.WallpaperEngine;
using DesktopOrganizer.Wallpapers.Windows;
using DesktopOrganizer.Widgets.Calendar;
using DesktopOrganizer.Widgets.Clock;
using DesktopOrganizer.Widgets.Management;

namespace DesktopOrganizer.App;

/// <summary>
/// 应用程序组合根与生命周期管理：
/// 路径 → 配置 → 日志 → 单实例 → 会话标记 → 数据库 → 服务 → ViewModel → 主窗口 → 托盘常驻。
/// 同时注册全局未处理异常捕获，确保异常时写日志、尽力恢复桌面状态并释放单实例锁。
/// </summary>
public partial class App : Application
{
    private AppPaths? _paths;
    private JsonAppConfigurationService? _configurationService;
    private IAppLogger? _logger;
    private IAppSettingsService? _settingsService;
    private ISessionMarkerService? _sessionMarkerService;
    private ISingleInstanceService? _singleInstanceService;
    private ITrayService? _trayService;
    private MainWindow? _mainWindow;
    private MainViewModel? _mainViewModel;
    private DesktopOrganizeViewModel? _desktopOrganizeViewModel;
    private AppearanceViewModel? _appearanceViewModel;
    private WidgetsViewModel? _widgetsViewModel;
    private WallpapersViewModel? _wallpapersViewModel;
    private WallpaperManager? _wallpaperManager;
    private IDesktopGroupService? _groupService;
    private IShellFileService? _shellFileService;
    private AppThemeManager? _themeManager;
    private DesktopLayoutCoordinator? _desktopCoordinator;
    private WidgetManager? _widgetManager;
    private WpfDesktopGroupPanelHost? _groupPanelHost;
    private ShellDesktopIconHost? _desktopIconHost;
    private IAutoStartService? _autoStartService;
    private bool _launchSilently;
    private bool _isExiting;
    private bool _isShuttingDown;
    private bool _isHandlingFatalException;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _launchSilently = e.Args.Any(arg =>
            string.Equals(arg, RegistryAutoStartService.AutoStartArgument, StringComparison.OrdinalIgnoreCase));
        RegisterGlobalExceptionHandlers();
        try
        {
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            _logger?.Error("应用启动失败", ex);
            MessageBox.Show(
                $"{AppInfo.DisplayName} 启动失败：{ex.Message}",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ShutdownSafely(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        UnregisterGlobalExceptionHandlers();
        DisposeDesktopLayer();
        try
        {
            _wallpapersViewModel?.Dispose();
            _wallpaperManager?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放壁纸管理器失败", ex);
        }

        try
        {
            _trayService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("退出时释放系统托盘失败", ex);
        }

        try
        {
            _singleInstanceService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("退出时释放单实例服务失败", ex);
        }

        base.OnExit(e);
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void UnregisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
    }

    private async Task InitializeAsync()
    {
        _paths = AppPaths.CreateDefault();
        _paths.EnsureDirectories();

        _configurationService = new JsonAppConfigurationService(_paths.ConfigPath, _paths.CacheDirectory);
        var runtimeConfig = await _configurationService.LoadAsync();
        _logger = new FileLogger(_paths.LogsDirectory, runtimeConfig.LogLevel, runtimeConfig.LogRetentionDays);
        if (_configurationService.LastLoadWarning is { } warning)
        {
            _logger.Warn(warning);
        }

        _logger.Info($"{AppInfo.DisplayName} v{AppInfo.Version} 启动，数据目录：{_paths.RootDirectory}");

        _singleInstanceService = new MutexSingleInstanceService();
        if (!_singleInstanceService.TryAcquire())
        {
            _logger.Info("检测到已有实例正在运行，已发送激活请求，本进程退出");
            ShutdownSafely(0);
            return;
        }

        _singleInstanceService.ActivationRequested += OnActivationRequested;

        _sessionMarkerService = new FileSessionMarkerService(_paths.SessionLockPath);
        await _sessionMarkerService.InitializeAsync();
        if (_sessionMarkerService.LastSessionCrashed)
        {
            _logger.Warn(
                $"检测到上次会话异常退出，将执行恢复对账。上次会话信息：{_sessionMarkerService.PreviousSessionInfo ?? "无记录"}");
        }
        else
        {
            _logger.Info("会话标记已写入");
        }

        var connectionFactory = new SqliteConnectionFactory(_paths.DatabasePath);
        var databaseInitializer = new SqliteDatabaseInitializer(connectionFactory);
        try
        {
            await databaseInitializer.InitializeAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("数据库初始化失败，应用退出", ex);
            MessageBox.Show(
                "数据库初始化失败，程序无法继续运行。\n\n" +
                $"数据库路径：{_paths.DatabasePath}\n错误信息：{ex.Message}",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            await ExitApplicationAsync(exitCode: 1, reason: "数据库初始化失败");
            return;
        }

        _logger.Info("SQLite 数据库初始化完成");

        var settingsRepository = new SqliteAppSettingsRepository(connectionFactory);
        _settingsService = new AppSettingsService(settingsRepository, _logger);
        var preferences = await _settingsService.LoadAsync();
        _themeManager = new AppThemeManager();
        _themeManager.ThemeChanged += OnThemeChanged;
        _themeManager.Apply(preferences.Theme);
        _logger.Info($"全局配置已加载（主题：{preferences.Theme}）");

        var groupRepository = new SqliteDesktopGroupRepository(connectionFactory);
        var itemRepository = new SqliteDesktopItemRepository(connectionFactory);
        var groupService = new DesktopGroupService(groupRepository, _settingsService, _logger);
        _groupService = groupService;
        var itemService = new DesktopItemService(itemRepository);
        var monitorService = new MonitorService();
        _shellFileService = new ShellFileService(_logger);
        _desktopIconHost = new ShellDesktopIconHost(monitorService, _logger);
        _groupPanelHost = new WpfDesktopGroupPanelHost(monitorService, _logger);
        _groupPanelHost.ApplyTheme(_themeManager.IsLightEffective);
        _groupPanelHost.ApplyGlobalLayoutLock(preferences.LayoutLocked);
        _groupPanelHost.ActionRequested += OnDesktopGroupActionRequested;

        var widgetRepository = new SqliteWidgetRepository(connectionFactory);
        _widgetManager = new WidgetManager(
            widgetRepository,
            _settingsService,
            monitorService,
            new IWidgetFactory[]
            {
                new DigitalClockWidgetFactory(_logger),
                new AnalogClockWidgetFactory(_logger),
                new CalendarWidgetFactory(_logger)
            },
            _logger);
        _widgetManager.SetGlobalLayoutLocked(preferences.LayoutLocked);
        _desktopCoordinator = new DesktopLayoutCoordinator(
            groupService,
            itemService,
            _desktopIconHost,
            _groupPanelHost,
            monitorService,
            _settingsService,
            _logger);
        var autoOrganizeService = new AutoOrganizeService(
            _desktopIconHost,
            itemService,
            groupService,
            monitorService,
            _logger);
        var desktopWallpaperService = new WindowsDesktopWallpaperService(_logger);
        var ddwProvider = new DdwWallpaperProvider(
            _paths.DdwWallpapersDirectory,
            _paths.WallpaperCacheDirectory,
            desktopWallpaperService,
            _logger);
        var wallpaperEngineProvider = new WallpaperEngineProvider(
            logger: _logger,
            localLibraryDirectory: _paths.LocalWallpaperEngineDirectory);
        _wallpaperManager = new WallpaperManager(
            ddwProvider,
            wallpaperEngineProvider,
            _paths.WallpaperStatePath,
            _logger);

        _autoStartService = new RegistryAutoStartService(logger: _logger);
        _trayService = new ShellTrayService(_logger);
        _trayService.Initialize();
        _trayService.SetLayoutLocked(preferences.LayoutLocked);
        SubscribeTrayEvents();

        _desktopOrganizeViewModel = new DesktopOrganizeViewModel(
            groupService,
            itemService,
            monitorService,
            _desktopCoordinator,
            _settingsService,
            autoOrganizeService)
        {
            RequestGroupName = PromptGroupName,
            ConfirmDelete = ConfirmDeleteGroup,
            ConfirmAutoOrganize = ConfirmAutoOrganize
        };
        _appearanceViewModel = new AppearanceViewModel(
            groupService,
            _settingsService,
            _desktopCoordinator,
            ApplyTheme);
        _widgetsViewModel = new WidgetsViewModel(_widgetManager, monitorService);
        _wallpapersViewModel = new WallpapersViewModel(_wallpaperManager)
        {
            PickDdwFile = PickDdwFile,
            ConfirmRemove = ConfirmRemoveWallpaper,
            OpenWallpaperFolder = OpenWallpaperFolder
        };
        _mainViewModel = new MainViewModel(
            _desktopOrganizeViewModel,
            _widgetsViewModel,
            _wallpapersViewModel,
            _appearanceViewModel,
            new GeneralSettingsViewModel(
                _autoStartService,
                _settingsService,
                () => _ = ExitApplicationAsync(exitCode: 0, reason: "用户点击通用设置中的退出软件"),
                _logger));
        _mainWindow = new MainWindow { DataContext = _mainViewModel };
        ApplyWindowPlacement(_mainWindow, _configurationService.Current.MainWindow);
        _mainWindow.Closing += OnMainWindowClosing;
        MainWindow = _mainWindow;
        if (_launchSilently)
        {
            _logger.Info("以开机启动模式运行：主管理窗口保持隐藏，驻留系统托盘");
        }
        else
        {
            _mainWindow.Show();
            _logger.Info("主管理窗口已显示，进入后台常驻");
        }

        try
        {
            var defaultGroupInitializer = new DefaultGroupInitializer(
                groupService,
                monitorService,
                _settingsService,
                _logger);
            await defaultGroupInitializer.EnsureInitializedAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("初始化默认桌面分组失败", ex);
        }

        try
        {
            await _desktopCoordinator.InitializeAsync();
            _logger.Info("桌面分组层初始化完成（方案 A′ 镂空覆盖层）");
        }
        catch (Exception ex)
        {
            _logger.Error("桌面分组层初始化失败，桌面分组功能暂不可用", ex);
        }

        try
        {
            await _desktopOrganizeViewModel.RefreshAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("刷新桌面整理页分组列表失败", ex);
        }

        try
        {
            await _widgetManager.RestoreLayoutAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("恢复桌面小组件失败", ex);
        }

        try
        {
            await _widgetsViewModel.RefreshAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("刷新小组件列表失败", ex);
        }

        try
        {
            await _wallpaperManager.RestoreActiveAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("恢复壁纸状态失败", ex);
        }
    }

    private async Task ToggleAllWidgetsVisibleAsync(bool visible)
    {
        if (_widgetManager is null)
        {
            return;
        }

        try
        {
            if (visible)
            {
                await _widgetManager.ShowAllAsync();
            }
            else
            {
                await _widgetManager.HideAllAsync();
            }

            if (_widgetsViewModel is not null)
            {
                await _widgetsViewModel.RefreshAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("切换全部桌面组件显示状态失败", ex);
        }
    }

    private string? PromptGroupName(string title, string initialName)
    {
        var dialog = new GroupNameDialog(title, initialName);
        if (_mainWindow is { IsVisible: true })
        {
            dialog.Owner = _mainWindow;
        }

        return dialog.ShowDialog() == true ? dialog.GroupName : null;
    }

    private bool ConfirmDeleteGroup(string groupName)
    {
        return MessageBox.Show(
            $"确定要删除分组「{groupName}」吗？\n\n删除后组内图标恢复为未分组状态，不会删除桌面文件。",
            AppInfo.DisplayName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private bool ConfirmAutoOrganize(AutoOrganizePreview preview)
    {
        var dialog = new AutoOrganizePreviewDialog(preview);
        if (_mainWindow is { IsVisible: true })
        {
            dialog.Owner = _mainWindow;
        }

        return dialog.ShowDialog() == true;
    }

    private string? PickDdwFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 DDW 动态壁纸文件",
            Filter = "DDW 动态壁纸 (*.ddw)|*.ddw|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        var result = _mainWindow is { IsVisible: true } ? dialog.ShowDialog(_mainWindow) : dialog.ShowDialog();
        return result == true ? dialog.FileName : null;
    }

    private bool ConfirmRemoveWallpaper(string name)
    {
        return MessageBox.Show(
            $"确定要删除 DDW 主题「{name}」吗？\n\n仅删除软件壁纸库中的主题文件或文件夹，不会修改系统当前桌面壁纸。",
            AppInfo.DisplayName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void OpenWallpaperFolder()
    {
        if (_paths is null)
        {
            return;
        }

        Directory.CreateDirectory(_paths.WallpapersDirectory);
        Directory.CreateDirectory(_paths.DdwWallpapersDirectory);
        Directory.CreateDirectory(_paths.LocalWallpaperEngineDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_paths.WallpapersDirectory}\"")
        {
            UseShellExecute = true
        });
    }

    private void ApplyTheme(AppTheme theme)
    {
        _themeManager?.Apply(theme);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        _groupPanelHost?.ApplyTheme(_themeManager?.IsLightEffective ?? false);
    }

    /// <summary>桌面分组标题栏右键菜单操作（M3.1）：重命名 / 折叠展开 / 锁定解锁 / 删除。</summary>
    private async void OnDesktopGroupActionRequested(object? sender, DesktopGroupActionRequestedEventArgs e)
    {
        if (_desktopCoordinator is null || _groupService is null)
        {
            return;
        }

        try
        {
            var group = (await _groupService.GetGroupsAsync()).FirstOrDefault(item =>
                string.Equals(item.Id, e.GroupId, StringComparison.Ordinal));
            if (group is null)
            {
                return;
            }

            switch (e.Action)
            {
                case DesktopGroupPanelAction.Rename:
                {
                    var input = PromptGroupName("重命名分组", group.Name);
                    if (input is null)
                    {
                        return;
                    }

                    var newName = input.Trim();
                    if (newName.Length == 0 || string.Equals(newName, group.Name, StringComparison.Ordinal))
                    {
                        return;
                    }

                    await _desktopCoordinator.RenameGroupAsync(group.Id, newName);
                    break;
                }

                case DesktopGroupPanelAction.ToggleCollapse:
                    await _desktopCoordinator.SetCollapsedAsync(group.Id, !group.IsCollapsed);
                    break;

                case DesktopGroupPanelAction.ToggleLock:
                    await _desktopCoordinator.SetLockedAsync(group.Id, !group.IsLocked);
                    break;

                case DesktopGroupPanelAction.Delete:
                    if (!ConfirmDeleteGroup(group.Name))
                    {
                        return;
                    }

                    await _desktopCoordinator.DeleteGroupAsync(group.Id);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("处理桌面分组标题栏菜单操作失败", ex);
            MessageBox.Show(
                $"操作失败：{ex.Message}",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void SubscribeTrayEvents()
    {
        if (_trayService is null)
        {
            return;
        }

        _trayService.OpenCenterRequested += (_, _) => Dispatcher.InvokeAsync(ShowMainWindow);
        _trayService.SettingsRequested += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            ShowMainWindow();
            _mainViewModel?.NavigateToGeneralSettings();
        });
        _trayService.ShowAllWidgetsRequested += (_, _) => _ = ToggleAllWidgetsVisibleAsync(true);
        _trayService.HideAllWidgetsRequested += (_, _) => _ = ToggleAllWidgetsVisibleAsync(false);
        _trayService.ToggleLayoutLockedRequested += (_, _) => _ = ToggleLayoutLockedAsync();
        _trayService.CheckUpdateRequested += (_, _) => Dispatcher.InvokeAsync(CheckForUpdates);
        _trayService.ExitRequested += (_, _) => _ = ExitApplicationAsync(exitCode: 0, reason: "用户点击托盘退出软件");
    }

    private void OnActivationRequested(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(ShowMainWindow);
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
        _logger?.Info("显示主管理窗口");
    }

    private void OnMainWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_isExiting || _isShuttingDown)
        {
            return;
        }

        e.Cancel = true;
        _mainWindow?.Hide();
        _logger?.Info("管理窗口已隐藏到系统托盘，后台继续运行");
    }

    private async Task ToggleLayoutLockedAsync()
    {
        if (_settingsService is null || _trayService is null)
        {
            return;
        }

        try
        {
            var preferences = await _settingsService.LoadAsync();
            preferences.LayoutLocked = !preferences.LayoutLocked;
            await _settingsService.SaveAsync(preferences);
            _trayService.SetLayoutLocked(preferences.LayoutLocked);
            _groupPanelHost?.ApplyGlobalLayoutLock(preferences.LayoutLocked);
            _widgetManager?.SetGlobalLayoutLocked(preferences.LayoutLocked);
            _logger?.Info($"锁定桌面布局：{(preferences.LayoutLocked ? "已开启" : "已关闭")}（分组面板与桌面组件同步生效）");
        }
        catch (Exception ex)
        {
            _logger?.Error("切换锁定桌面布局状态失败", ex);
        }
    }

    private void CheckForUpdates()
    {
        var result = MessageBox.Show(
            $"当前版本：v{AppInfo.Version}\n\n将打开 GitHub Releases 页面查看最新版本，是否继续？",
            $"{AppInfo.DisplayName} - 检查更新",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(AppInfo.ReleasesUrl) { UseShellExecute = true });
            _logger?.Info($"已打开 GitHub Releases 页面：{AppInfo.ReleasesUrl}");
        }
        catch (Exception ex)
        {
            _logger?.Error("打开 GitHub Releases 页面失败", ex);
            MessageBox.Show(
                "无法打开浏览器，请手动访问：\n" + AppInfo.ReleasesUrl,
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private async Task ExitApplicationAsync(int exitCode, string reason)
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _isShuttingDown = true;
        _logger?.Info($"开始退出应用：{reason}");

        try
        {
            await SaveWindowPlacementAsync();
        }
        catch (Exception ex)
        {
            _logger?.Error("退出前保存窗口位置失败", ex);
        }

        try
        {
            if (_sessionMarkerService is not null)
            {
                await _sessionMarkerService.MarkCleanExitAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("删除会话标记失败", ex);
        }

        try
        {
            if (_widgetManager is not null)
            {
                await _widgetManager.SaveLayoutAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("退出前保存小组件布局失败", ex);
        }

        DisposeDesktopLayer();

        try
        {
            _wallpapersViewModel?.Dispose();
            _wallpaperManager?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放壁纸管理器失败", ex);
        }

        try
        {
            _trayService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放系统托盘失败", ex);
        }

        try
        {
            _singleInstanceService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放单实例服务失败", ex);
        }

        _logger?.Info("应用正常退出");
        Shutdown(exitCode);
    }

    private async Task SaveWindowPlacementAsync()
    {
        if (_configurationService is null)
        {
            return;
        }

        var config = _configurationService.Current;
        config.MainWindow = CaptureWindowPlacement();
        await _configurationService.SaveAsync(config);
    }

    private MainWindowPlacement? CaptureWindowPlacement()
    {
        if (_mainWindow is null)
        {
            return _configurationService?.Current.MainWindow;
        }

        var bounds = _mainWindow.WindowState == WindowState.Normal
            ? new Rect(_mainWindow.Left, _mainWindow.Top, _mainWindow.Width, _mainWindow.Height)
            : _mainWindow.RestoreBounds;
        return new MainWindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            IsMaximized = _mainWindow.WindowState == WindowState.Maximized
        };
    }

    private static void ApplyWindowPlacement(Window window, MainWindowPlacement? placement)
    {
        if (placement is null)
        {
            return;
        }

        if (placement.Width >= window.MinWidth)
        {
            window.Width = placement.Width;
        }

        if (placement.Height >= window.MinHeight)
        {
            window.Height = placement.Height;
        }

        if (IsWindowPositionVisible(placement))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = placement.Left;
            window.Top = placement.Top;
        }

        if (placement.IsMaximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    private static bool IsWindowPositionVisible(MainWindowPlacement placement)
    {
        if (double.IsNaN(placement.Left) || double.IsNaN(placement.Top) ||
            double.IsInfinity(placement.Left) || double.IsInfinity(placement.Top))
        {
            return false;
        }

        const double minVisible = 80;
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
        var virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;
        return placement.Left + minVisible <= virtualRight &&
               placement.Left + placement.Width - minVisible >= virtualLeft &&
               placement.Top + minVisible <= virtualBottom &&
               placement.Top + placement.Height - minVisible >= virtualTop;
    }

    private void ShutdownSafely(int exitCode)
    {
        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        _isExiting = true;
        try
        {
            if (_sessionMarkerService is not null)
            {
                _sessionMarkerService.MarkCleanExitAsync().GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("启动失败退出时删除会话标记失败", ex);
        }

        DisposeDesktopLayer();
        _wallpapersViewModel?.Dispose();
        _wallpaperManager?.Dispose();

        try
        {
            _trayService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放系统托盘失败", ex);
        }

        try
        {
            _singleInstanceService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放单实例服务失败", ex);
        }

        Shutdown(exitCode);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        HandleFatalException(
            e.Exception,
            "UI 线程未处理异常",
            showMessage: !_isHandlingFatalException,
            shutdown: true);
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception
            ?? new InvalidOperationException($"未知未处理异常：{e.ExceptionObject}");
        HandleFatalException(exception, "应用域未处理异常", showMessage: false, shutdown: false);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.Error("后台任务未观察异常", e.Exception);
        e.SetObserved();
    }

    /// <summary>
    /// 致命异常统一处理：写日志 → 尽力恢复桌面状态 → 释放单实例锁 → 退出。
    /// 注意：不删除 session.lock，保留异常退出标记供下次启动检测与对账。
    /// </summary>
    private void HandleFatalException(Exception exception, string source, bool showMessage, bool shutdown)
    {
        if (_isHandlingFatalException)
        {
            return;
        }

        _isHandlingFatalException = true;
        _isExiting = true;
        _isShuttingDown = true;

        try
        {
            _logger?.Error($"发生未处理异常（{source}）", exception);
        }
        catch (Exception)
        {
            // 日志失败也不能阻碍退出流程
        }

        try
        {
            TryRestoreNativeDesktopState();
        }
        catch (Exception ex)
        {
            _logger?.Error("致命异常后恢复桌面状态失败", ex);
        }

        try
        {
            _trayService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("致命异常后释放系统托盘失败", ex);
        }

        try
        {
            _singleInstanceService?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("致命异常后释放单实例服务失败", ex);
        }

        if (showMessage)
        {
            try
            {
                MessageBox.Show(
                    $"{AppInfo.DisplayName} 发生未处理异常，程序将退出。\n\n错误信息：{exception.Message}",
                    AppInfo.DisplayName,
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch (Exception)
            {
                // 提示失败忽略，继续退出
            }
        }

        if (shutdown)
        {
            try
            {
                Shutdown(1);
            }
            catch (Exception)
            {
                Environment.Exit(1);
            }
        }
    }

    /// <summary>尽力恢复 Windows 原生桌面可见状态：关闭镂空覆盖层面板（不触碰原生桌面壳层）。</summary>
    private void TryRestoreNativeDesktopState()
    {
        DisposeDesktopLayer();
        if (_mainWindow is not null && _mainWindow.IsVisible)
        {
            _mainWindow.Hide();
        }
    }

    private void DisposeDesktopLayer()
    {
        try
        {
            _desktopCoordinator?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放桌面布局协调器失败", ex);
        }

        try
        {
            if (_groupPanelHost is not null)
            {
                _groupPanelHost.ActionRequested -= OnDesktopGroupActionRequested;
                _groupPanelHost.Dispose();
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("释放分组面板宿主失败", ex);
        }

        try
        {
            _desktopIconHost?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放桌面图标宿主失败", ex);
        }

        try
        {
            _widgetManager?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.Error("释放桌面小组件失败", ex);
        }

        _desktopCoordinator = null;
        _groupPanelHost = null;
        _desktopIconHost = null;
        _widgetManager = null;
    }
}
