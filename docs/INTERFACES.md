# Desktop Organizer 接口与数据设计

> 配套文档：[实现方案与里程碑计划](IMPLEMENTATION_PLAN.md)
> 依据：原设计方案的「整体项目架构设计」「本地数据存储设计」「未来壁纸功能的技术预留」「三个重要建议」等章节
> 文档状态：设计契约初稿；接口在对应里程碑实现时可补充实现细节，但不得改变原方案的功能范围与语义

## 1. 模块依赖与职责边界

| 工程 | 命名空间根 | 职责 | 允许出现的技术类型 |
| --- | --- | --- | --- |
| `DesktopOrganizer.App` | `DesktopOrganizer.App` | 应用入口、组合根、主管理窗口、Views / ViewModels / Resources / Styles | WPF / XAML、CommunityToolkit.Mvvm |
| `DesktopOrganizer.Core` | `DesktopOrganizer.Core` | 领域模型、接口、纯业务规则与服务 | 纯 C#（`System.*`），**不引用** WPF、Win32、COM、SQLite |
| `DesktopOrganizer.Desktop` | `DesktopOrganizer.Desktop` | 桌面分组显示层、桌面图标同步、Shell COM 集成 | WPF（仅分组面板视图与宿主窗口）、Win32 / Shell COM（仅 `ShellIntegration`） |
| `DesktopOrganizer.Widgets` | `DesktopOrganizer.Widgets` | 时钟、日历组件、组件宿主与管理 | WPF（仅组件视图与宿主窗口）、`System.Text.Json` |
| `DesktopOrganizer.Infrastructure` | `DesktopOrganizer.Infrastructure` | SQLite 数据库、JSON 配置、日志、Windows 系统能力（单实例、托盘、文件监控、显示器、开机启动） | Win32 / P/Invoke、SQLite、`System.Text.Json` |
| `DesktopOrganizer.Wallpapers` | `DesktopOrganizer.Wallpapers` | 壁纸扩展（M6 起启用：DDW 动态壁纸、Wallpaper Engine 本地资源管理、壁纸管理器） | `System.Text.Json`、Win32 / COM（仅 `Windows/`） |

依赖方向与隔离规则：

- `App` 是唯一组合根：手工创建实现类并按构造函数注入装配（不引入 DI 框架）。
- `Core` 被所有模块引用，自身不引用任何其他工程，保证分组 / 归类 / 布局规则可以在无桌面环境、无数据库环境下单元测试。
- `Desktop` 与 `Widgets` 只依赖 `Core`；对系统能力的调用通过 `Core.Interfaces` 中的抽象完成。
- **Shell COM、Win32 消息、窗口挂载只允许出现在 `Desktop/ShellIntegration`、`Desktop/DesktopHost`、`Widgets/WidgetHost`、`Infrastructure/Windows`**；分组业务服务不得直接引用任何 COM 接口类型或窗口句柄。
- 事件与异步约定：
  - 所有异步方法使用 `Task` / `Task<T>` 并接收 `CancellationToken`；
  - 底层事件（Shell 变更、显示器变化、托盘菜单）可能从非 UI 线程触发，事件订阅方负责切回 UI 线程（`Dispatcher`）；
  - 显示 / 隐藏窗口类宿主实现（`IDesktopGroupPanelHost`、`WidgetHost`、`ITrayService`）内部负责切到 UI 线程，调用方无需关心线程归属。

## 2. 坐标与显示器约定

- **所有持久化坐标与尺寸（`DesktopGroups`、`Widgets` 的 X / Y / Width / Height）均为物理像素，且 X / Y 相对于所属显示器（`MonitorId`）的左上角。** 显示器在虚拟桌面中的排列顺序或主屏切换不改变相对坐标语义。
- `MonitorId` 为 Windows 显示设备名（例如 `\\.\DISPLAY1`），来自 `EnumDisplayMonitors` / `GetMonitorInfo` 的 `szDevice`。
- 运行时 `MonitorDescriptor.Bounds` / `WorkArea` 为虚拟桌面全局物理像素（仅用于显示器管理）。
- **Shell 原始坐标 ↔ 显示器相对坐标的换算统一封装在 `ShellIntegration` 内部**，业务层与数据库只会接触归一化后的 `DesktopIconInfo` / `PixelPoint`。
- WPF 界面使用 DIP，视图层负责 DIP ↔ 物理像素换算（按 `PerMonitorV2` DPI 感知）；换算封装在 `Desktop/DesktopHost` 与 `Widgets/WidgetHost`。
- 分组与组件从一块显示器拖动到另一块显示器后，按目标显示器重新计算相对坐标并保存；显示器被移除时迁移回主显示器可视区（M5.2）。

## 3. 数据模型（`DesktopOrganizer.Core.Models`）

```csharp
namespace DesktopOrganizer.Core.Models;

/// <summary>物理像素坐标点（相对所属显示器左上角）。</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>物理像素矩形（相对所属显示器左上角）。</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

/// <summary>桌面分组，对应 DesktopGroups 表。</summary>
public sealed class DesktopGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string MonitorId { get; set; } = string.Empty;
    public string BackgroundColor { get; set; } = "#1F2A37";
    public double Opacity { get; set; } = 0.60;
    public bool IsCollapsed { get; set; }
    public bool IsLocked { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>桌面项目归属记录，对应 DesktopItems 表；仅已归入分组的项目才有记录。</summary>
public sealed class DesktopItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>图标 Key（DesktopIconInfo.Key）：文件系统项目为文件路径，系统虚拟图标为 shell:&lt;PIDL 十六进制&gt;。</summary>
    public string FilePath { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string GroupId { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}

/// <summary>小组件类型（数据库中存枚举名）。</summary>
public enum WidgetType
{
    DigitalClock,
    AnalogClock,
    Calendar
}

/// <summary>小组件实例，对应 Widgets 表。</summary>
public sealed class WidgetInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public WidgetType WidgetType { get; set; }
    public string MonitorId { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; }
    public string SettingsJson { get; set; } = "{}";
}

/// <summary>桌面自动整理分类。</summary>
public enum DesktopItemCategory
{
    Application,
    Image,
    Document,
    Video,
    Folder,
    Other
}

/// <summary>日历星期起始日。</summary>
public enum WeekStartDay
{
    Sunday,
    Monday
}

/// <summary>界面主题。</summary>
public enum AppTheme
{
    Dark,
    Light,
    System
}

/// <summary>显示器描述（运行时信息，不落库）。</summary>
public sealed record MonitorDescriptor(
    string MonitorId,      // 显示设备名，例如 \\.\DISPLAY1
    PixelRect Bounds,      // 虚拟桌面全局物理像素
    PixelRect WorkArea,
    double DpiScale,
    bool IsPrimary);

/// <summary>从桌面读取到的图标信息（运行时信息，不落库）。</summary>
public sealed class DesktopIconInfo
{
    /// <summary>文件系统路径；系统虚拟图标（此电脑、回收站等）为 null。</summary>
    public string? FilePath { get; init; }
    /// <summary>图标唯一标识：文件系统图标为文件路径；系统虚拟图标为 shell:&lt;PIDL 十六进制&gt;。</summary>
    public string? ItemKey { get; init; }
    /// <summary>分组归属、图标移动与事件识别统一使用的标识（未设置 ItemKey 时回退为 FilePath）。</summary>
    public string Key => !string.IsNullOrWhiteSpace(ItemKey) ? ItemKey! : FilePath ?? string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public bool IsFolder { get; init; }
    public bool IsVirtual => string.IsNullOrWhiteSpace(FilePath);
    public string MonitorId { get; init; } = string.Empty;
    /// <summary>相对所属显示器左上角的物理像素坐标（图标单元左上角）。</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}

/// <summary>分组面板描述（渲染层输入）。</summary>
public sealed record DesktopGroupPanel(
    string GroupId,
    string Name,
    string MonitorId,
    int X,
    int Y,
    int Width,
    int Height,
    string BackgroundColor,
    double Opacity,
    bool IsCollapsed,
    bool IsLocked);

/// <summary>桌面图标集合变化事件参数。</summary>
public sealed class DesktopIconsChangedEventArgs : EventArgs
{
    public DesktopChangeKind Kind { get; init; }
    public string? FilePath { get; init; }
    public string? OldFilePath { get; init; }
}

public enum DesktopChangeKind
{
    Added,
    Removed,
    Renamed,
    Moved,
    Refreshed   // 需要全量重新读取桌面图标
}

/// <summary>桌面目录文件监控事件参数。</summary>
public sealed class DesktopFileChangedEventArgs : EventArgs
{
    public string FilePath { get; init; } = string.Empty;
    public string? OldFilePath { get; init; }
    public DesktopFileChangeKind Kind { get; init; }
}

public enum DesktopFileChangeKind
{
    Created,
    Deleted,
    Renamed,
    Changed
}

/// <summary>自动整理预览结果。</summary>
public sealed class AutoOrganizePreview
{
    public IReadOnlyList<AutoOrganizeCategory> Categories { get; init; } = Array.Empty<AutoOrganizeCategory>();
}

public sealed class AutoOrganizeCategory
{
    public DesktopItemCategory Category { get; init; }
    /// <summary>计划归入的目标分组名称（同名分类分组）。</summary>
    public string TargetGroupName { get; init; } = string.Empty;
    /// <summary>目标分组是否已存在；false 表示确认执行时将自动创建。</summary>
    public bool TargetGroupExists { get; init; }
    public IReadOnlyList<DesktopIconInfo> Items { get; init; } = Array.Empty<DesktopIconInfo>();
}

/// <summary>软件全局配置（持久化在 AppSettings 表）。</summary>
public sealed class AppPreferences
{
    public bool AutoStart { get; set; }
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    public string Language { get; set; } = "zh-CN";
    public string DisplayMode { get; set; } = "Default";
    public bool LayoutLocked { get; set; }
    public bool WidgetsVisible { get; set; } = true;
    public bool GroupsVisible { get; set; } = true;
    /// <summary>是否已完成首次启动的默认分组初始化（M3.1）。</summary>
    public bool DefaultGroupsInitialized { get; set; }
}

/// <summary>运行时配置（持久化在 config.json）。</summary>
public sealed class AppRuntimeConfig
{
    public string LogLevel { get; set; } = "Information";
    public int LogRetentionDays { get; set; } = 7;
    public MainWindowPlacement? MainWindow { get; set; }
}

public sealed class MainWindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; } = 960;
    public double Height { get; set; } = 640;
    public bool IsMaximized { get; set; }
}
```

## 4. 数据库设计

### 4.1 存储位置与文件布局

```text
%AppData%\DesktopOrganizer\
├── desktop.db        # SQLite 数据库（路径固定，不支持配置修改）
├── config.json       # 运行时配置（见 4.5）
├── logs/             # 按天滚动的日志文件
└── cache/            # 缓存与会话标记（session.lock 等，可清理）
```

### 4.2 SQLite 初始化约定

- 每个连接打开后执行 `PRAGMA foreign_keys = ON;`。
- 连接使用 Microsoft.Data.Sqlite 内置连接池（`Pooling = true`），由连接池复用底层连接。
- 首次初始化按下方 DDL 建表，并执行 `PRAGMA user_version = 1;`；后续架构变更通过递增 `user_version` 实现迁移。
- 布尔值以 `INTEGER`（0 / 1）存储；`WidgetType` 以枚举名称字符串存储；时间相关值由服务层生成（ISO 8601）时使用文本，V1 数据表不含时间戳字段。
- 所有多行写入（如批量归类、重排 `SortOrder`、`AppSettings` 整体保存）必须在同一个连接与事务中完成。

### 4.3 表结构 DDL

```sql
CREATE TABLE IF NOT EXISTS DesktopGroups (
    Id              TEXT    NOT NULL PRIMARY KEY,
    Name            TEXT    NOT NULL,
    X               INTEGER NOT NULL DEFAULT 0,
    Y               INTEGER NOT NULL DEFAULT 0,
    Width           INTEGER NOT NULL,
    Height          INTEGER NOT NULL,
    MonitorId       TEXT    NOT NULL,
    BackgroundColor TEXT    NOT NULL DEFAULT '#1F2A37',
    Opacity         REAL    NOT NULL DEFAULT 0.6 CHECK (Opacity >= 0.0 AND Opacity <= 1.0),
    IsCollapsed     INTEGER NOT NULL DEFAULT 0 CHECK (IsCollapsed IN (0, 1)),
    IsLocked        INTEGER NOT NULL DEFAULT 0 CHECK (IsLocked IN (0, 1)),
    SortOrder       INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS DesktopItems (
    Id          TEXT    NOT NULL PRIMARY KEY,
    FilePath    TEXT    NOT NULL COLLATE NOCASE UNIQUE,
    DisplayName TEXT    NOT NULL,
    GroupId     TEXT    NOT NULL,
    SortOrder   INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY (GroupId) REFERENCES DesktopGroups (Id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_DesktopItems_GroupId_SortOrder
    ON DesktopItems (GroupId, SortOrder);

CREATE TABLE IF NOT EXISTS Widgets (
    Id           TEXT    NOT NULL PRIMARY KEY,
    WidgetType   TEXT    NOT NULL CHECK (WidgetType IN ('DigitalClock', 'AnalogClock', 'Calendar')),
    MonitorId    TEXT    NOT NULL,
    X            INTEGER NOT NULL DEFAULT 0,
    Y            INTEGER NOT NULL DEFAULT 0,
    Width        INTEGER NOT NULL,
    Height       INTEGER NOT NULL,
    IsVisible    INTEGER NOT NULL DEFAULT 1 CHECK (IsVisible IN (0, 1)),
    IsLocked     INTEGER NOT NULL DEFAULT 0 CHECK (IsLocked IN (0, 1)),
    SettingsJson TEXT    NOT NULL DEFAULT '{}'
);

CREATE TABLE IF NOT EXISTS AppSettings (
    Key   TEXT NOT NULL PRIMARY KEY,
    Value TEXT NOT NULL
);
```

字段语义补充：

| 表 | 说明 |
| --- | --- |
| `DesktopGroups` | `Id` 为 32 位无连字符 GUID 字符串；`Name` 在服务层校验非空、最长 30 字符且不重名（不区分大小写）；`BackgroundColor` 格式 `#RRGGBB`；`Opacity` 取值 0.0–1.0；`SortOrder` 为分组列表顺序 |
| `DesktopItems` | 只保存已归入分组的项目，未分组项目不建记录；`FilePath` 列名保留兼容（v1.0.0 未改名），实际存储图标 Key（`DesktopIconInfo.Key`）：文件系统项目为文件路径，系统虚拟图标（回收站 / 此电脑 / 控制面板等）为 `shell:<PIDL 十六进制>`；唯一且不区分大小写，保证同一项目最多属于一个分组；`DisplayName` 随桌面重命名同步更新；删除分组时由外键 `ON DELETE CASCADE` 级联删除归属记录（图标回到未分组状态）；`IShellFileService` 所有文件操作入口对 `shell:` 前缀 Key 抛出 `NotSupportedException`，不执行文件操作 |
| `Widgets` | `Width` / `Height` 为组件尺寸；`SettingsJson` 保存组件个性化配置（见 6.4）；`Id` 为组件实例 ID，同类型可有多个实例 |
| `AppSettings` | 通用配置键值表，键约定见 4.4 |

### 4.4 AppSettings 键约定

| Key | 值类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `autoStart` | 布尔（`true` / `false`） | `false` | 开机启动开关（与注册表状态同步） |
| `theme` | 字符串（`Dark` / `Light` / `System`） | `Dark` | 界面主题 |
| `language` | 字符串 | `zh-CN` | 界面语言；V1 仅简体中文，保留配置项 |
| `displayMode` | 字符串 | `Default` | 显示模式；可选值在 M3 外观实现时细化，先保留该键 |
| `layoutLocked` | 布尔 | `false` | 托盘「锁定桌面布局」全局开关 |
| `widgetsVisible` | 布尔 | `true` | 托盘「显示 / 隐藏全部桌面组件」状态 |
| `groupsVisible` | 布尔 | `true` | 「隐藏 / 显示全部分组」状态 |
| `defaultGroupsInitialized` | 布尔 | `false` | M3.1 首次启动默认 4 分组是否已初始化（置 true 后即使用户删除全部分组也不再自动创建） |

读取时遇到未知键忽略；缺失或非法值回退默认值并记录日志。

### 4.5 config.json

```json
{
  "logLevel": "Information",
  "logRetentionDays": 7,
  "mainWindow": {
    "left": 100,
    "top": 100,
    "width": 960,
    "height": 640,
    "isMaximized": false
  }
}
```

- 文件缺失或 JSON 损坏时自动重建为默认值（损坏文件改名备份到 `logs/` 或 `cache/` 并记录日志）。
- 使用 `System.Text.Json`，属性名采用 camelCase。

## 5. 核心接口（`DesktopOrganizer.Core.Interfaces`）

> 以下为设计契约初稿。实现类可增加私有/内部成员，但接口成员语义不得偏离；确需调整接口时同步更新本文件与 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md)。

### 5.1 小组件接口

```csharp
namespace DesktopOrganizer.Core.Interfaces;

/// <summary>
/// 所有桌面小组件的统一接口（原方案定义，方法签名保持一致）。
/// 生命周期：Initialize → Show / Hide → SaveSettings → Dispose。
/// </summary>
public interface IDesktopWidget
{
    string Id { get; }
    string Name { get; }
    void Initialize();
    void Show();
    void Hide();
    void SaveSettings();
    void Dispose();
}

/// <summary>按组件类型创建组件实例的工厂。</summary>
public interface IWidgetFactory
{
    WidgetType WidgetType { get; }
    IDesktopWidget Create(WidgetInstance instance);
}

/// <summary>统一组件管理：添加、删除、显隐、锁定、布局保存与恢复。</summary>
public interface IWidgetManager
{
    Task<IReadOnlyList<WidgetInstance>> GetWidgetsAsync(CancellationToken cancellationToken = default);

    /// <summary>在指定显示器的默认位置创建组件实例并显示。</summary>
    Task<IDesktopWidget> AddAsync(WidgetType widgetType, string monitorId, CancellationToken cancellationToken = default);

    Task RemoveAsync(string widgetId, CancellationToken cancellationToken = default);
    Task SetVisibleAsync(string widgetId, bool visible, CancellationToken cancellationToken = default);
    Task SetLockedAsync(string widgetId, bool locked, CancellationToken cancellationToken = default);

    Task ShowAllAsync(CancellationToken cancellationToken = default);
    Task HideAllAsync(CancellationToken cancellationToken = default);

    /// <summary>保存全部组件的位置、尺寸、显示 / 锁定状态与配置。</summary>
    Task SaveLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>从数据库恢复全部组件并显示（IsVisible = true 的组件）。</summary>
    Task RestoreLayoutAsync(CancellationToken cancellationToken = default);
}
```

契约说明：

- `IDesktopWidget` 的方法签名与原方案完全一致；是否使用异步由内部实现决定，接口保持同步形式。
- `Initialize()`：加载 `SettingsJson` 并构建视图资源；`SaveSettings()`：把当前配置写回 `WidgetInstance.SettingsJson` 并持久化；`Dispose()`：停止定时器、关闭窗口、释放资源。
- `WidgetManager` 负责在调用 `IDesktopWidget` 前后执行持久化与线程调度；隐藏组件调用 `Hide()`，重新显示调用 `Show()`。
- 隐藏全部组件后各组件内部定时器必须停止；重新显示时恢复。

### 5.2 桌面整理领域服务

```csharp
/// <summary>桌面分组管理。</summary>
public interface IDesktopGroupService
{
    Task<IReadOnlyList<DesktopGroup>> GetGroupsAsync(CancellationToken cancellationToken = default);

    Task<DesktopGroup> CreateGroupAsync(
        string name,
        string monitorId,
        PixelRect bounds,
        CancellationToken cancellationToken = default);

    Task RenameGroupAsync(string groupId, string newName, CancellationToken cancellationToken = default);
    Task DeleteGroupAsync(string groupId, CancellationToken cancellationToken = default);
    Task UpdateBoundsAsync(string groupId, int x, int y, int width, int height, CancellationToken cancellationToken = default);

    /// <summary>更新分组所属显示器与位置尺寸（M3.2 跨显示器拖动 / 缩放完成后保存）。</summary>
    Task UpdatePlacementAsync(string groupId, string monitorId, PixelRect bounds, CancellationToken cancellationToken = default);

    Task SetAppearanceAsync(string groupId, string backgroundColor, double opacity, CancellationToken cancellationToken = default);
    Task SetCollapsedAsync(string groupId, bool isCollapsed, CancellationToken cancellationToken = default);
    Task SetLockedAsync(string groupId, bool locked, CancellationToken cancellationToken = default);

    /// <summary>隐藏 / 显示全部分组；隐藏时归属记录保留，显示时按归属重新排布。</summary>
    Task SetAllVisibleAsync(bool visible, CancellationToken cancellationToken = default);
}

/// <summary>桌面项目归属记录管理。</summary>
public interface IDesktopItemService
{
    Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default);
    Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>将桌面项目归入分组；已归属其他分组时更新为当前分组。</summary>
    Task AssignToGroupAsync(string filePath, string displayName, string groupId, CancellationToken cancellationToken = default);

    /// <summary>从分组移除（图标恢复为未分组）。</summary>
    Task RemoveFromGroupAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>按给定顺序重写组内 SortOrder（0..n-1）。</summary>
    Task ReorderGroupAsync(string groupId, IReadOnlyList<string> orderedFilePaths, CancellationToken cancellationToken = default);

    /// <summary>桌面文件重命名后同步更新路径与显示名。</summary>
    Task SyncRenamedAsync(string oldFilePath, string newFilePath, string newDisplayName, CancellationToken cancellationToken = default);
}

/// <summary>桌面自动整理（两段式：先预览，用户确认后执行）。</summary>
public interface IAutoOrganizeService
{
    /// <summary>按原方案分类规则归类单个桌面项目。</summary>
    DesktopItemCategory Classify(string filePath, bool isFolder);

    /// <summary>扫描当前未分组桌面项目并生成分类预览，不修改任何数据。</summary>
    Task<AutoOrganizePreview> PreviewAsync(CancellationToken cancellationToken = default);

    /// <summary>按预览结果执行归类：按需创建同名分组并写入归属，不移动源文件。</summary>
    Task ApplyAsync(AutoOrganizePreview preview, CancellationToken cancellationToken = default);
}

/// <summary>布局保存、恢复与异常会话处理。</summary>
public interface ILayoutService
{
    /// <summary>上次会话是否异常退出（由 cache/session.lock 判定）。</summary>
    bool LastSessionCrashed { get; }

    /// <summary>保存当前分组与组件布局（各变更操作结束后调用，退出前也必须调用）。</summary>
    Task SaveLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>启动时恢复分组、图标归属、组件布局与显示状态。</summary>
    Task RestoreLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>异常退出后清理会话标记并以数据库为准对账桌面状态。</summary>
    Task CleanupAbnormalSessionAsync(CancellationToken cancellationToken = default);
}
```

纯业务规则类（位于 `DesktopOrganizer.Core.Services`，无副作用、可直接单元测试）：

| 类 | 职责 |
| --- | --- |
| `DesktopItemClassifier` | 实现 6.1 的分类规则（`IAutoOrganizeService.Classify` 委托给它） |
| `GroupHitTester` | 实现 6.2 的图标归属判定（中心点、内容区、Z 序、折叠排除） |
| `GroupIconGridLayout` | 实现 6.2 / 6.3 的网格排布、图标排序编号、尺寸约束计算 |
| `GroupNameValidator` | 分组名称校验（非空、去空白、最长 30、不重名） |
| `GroupGridMetrics` | 网格与面板布局常量（见 6.3） |

### 5.3 底层桌面与系统适配接口

> 这一组接口是「底层桌面适配独立封装」的边界：方案 A（原生 Shell 集成）与将来可能的方案 B（自建桌面显示层）都实现同一组接口，业务层不感知差异。

```csharp
/// <summary>桌面图标宿主：枚举图标、读取位置、移动图标，并上报桌面壳层变化。</summary>
public interface IDesktopIconHost
{
    Task<IReadOnlyList<DesktopIconInfo>> GetIconsAsync(CancellationToken cancellationToken = default);

    /// <summary>将指定图标移动到目标位置（相对所属显示器左上角的物理像素）。不移动文件；itemKey 为 DesktopIconInfo.Key（文件路径或虚拟图标标识）。</summary>
    Task<bool> SetIconPositionAsync(
        string itemKey,
        string monitorId,
        PixelPoint position,
        CancellationToken cancellationToken = default);

    /// <summary>批量移动多个图标（拖动实时跟随与最终排布），只刷新一次桌面快照，返回成功移动数量。</summary>
    Task<int> SetIconPositionsAsync(
        string monitorId,
        IReadOnlyList<DesktopIconMove> moves,
        CancellationToken cancellationToken = default);

    /// <summary>强制重新枚举桌面图标。</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);

    /// <summary>桌面图标新增 / 删除 / 重命名 / 移动或需全量刷新；FilePath 字段承载图标 Key（文件路径或虚拟图标标识）。</summary>
    event EventHandler<DesktopIconsChangedEventArgs>? IconsChanged;

    /// <summary>Windows Explorer 重启或桌面 Shell 视图重建。</summary>
    event EventHandler? ShellRestarted;
}

/// <summary>分组面板宿主：显示 / 更新 / 隐藏桌面分组背景面板（位于桌面图标后方）。</summary>
public interface IDesktopGroupPanelHost
{
    /// <summary>桌面分组标题栏右键菜单操作（重命名 / 折叠展开 / 锁定解锁 / 删除），由上层弹出对话框并执行变更。</summary>
    event EventHandler<DesktopGroupActionRequestedEventArgs>? ActionRequested;

    /// <summary>标题栏拖动 / 边缘缩放完成后的最终位置、尺寸与所属显示器（M3.2），由上层保存并重排图标。</summary>
    event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanged;

    /// <summary>拖动 / 缩放过程中的实时边界（节流后触发），仅用于图标实时跟随预览，不落库。</summary>
    event EventHandler<DesktopGroupBoundsChangedEventArgs>? BoundsChanging;

    Task ShowPanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default);
    Task UpdatePanelAsync(DesktopGroupPanel panel, CancellationToken cancellationToken = default);
    Task HidePanelAsync(string groupId, CancellationToken cancellationToken = default);
    Task HideAllPanelsAsync(CancellationToken cancellationToken = default);
}

/// <summary>桌面目录文件监控（用户桌面与公共桌面）。</summary>
public interface IDesktopFileMonitor
{
    event EventHandler<DesktopFileChangedEventArgs>? Changed;
    void Start();
    void Stop();
}

/// <summary>Windows Shell 文件操作（打开、定位、重命名、删除到回收站）。</summary>
public interface IShellFileService
{
    void Open(string filePath);
    void OpenContainingFolder(string filePath);
    Task RenameAsync(string filePath, string newName, CancellationToken cancellationToken = default);
    Task DeleteToRecycleBinAsync(string filePath, CancellationToken cancellationToken = default);
}

/// <summary>显示器信息与变化通知。</summary>
public interface IMonitorService
{
    IReadOnlyList<MonitorDescriptor> GetMonitors();
    MonitorDescriptor GetPrimaryMonitor();
    event EventHandler? MonitorsChanged;
}

/// <summary>开机启动（当前用户注册表 Run 项）。</summary>
public interface IAutoStartService
{
    Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default);
    Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
}
```

契约说明：

- 方案 A′（D-11）下不提供单图标隐藏能力，接口已移除 `SetIconsVisibleAsync`；折叠 / 隐藏分组按 D-9 通过移动图标回桌面自由区实现，不移动源文件。
- `IDesktopIconHost` 实现内部负责订阅 Shell 通知与 Explorer 重启检测，所有事件参数中的路径与坐标均为归一化后的值。
- `IMonitorService.MonitorsChanged` 在分辨率变化、DPI 变化、显示器热插拔时触发；事件订阅方重新读取显示器并校正布局。
- `IShellFileService.DeleteToRecycleBinAsync` 必须进入 Windows 回收站，禁止永久删除。

### 5.4 应用与系统服务

```csharp
/// <summary>系统托盘图标与右键菜单（菜单项与原方案一致）。</summary>
public interface ITrayService : IDisposable
{
    void Initialize();

    /// <summary>同步「锁定桌面布局」菜单项的勾选状态。</summary>
    void SetLayoutLocked(bool locked);

    event EventHandler? OpenCenterRequested;
    event EventHandler? ShowAllWidgetsRequested;
    event EventHandler? HideAllWidgetsRequested;
    event EventHandler? ToggleLayoutLockedRequested;
    event EventHandler? SettingsRequested;
    event EventHandler? CheckUpdateRequested;
    event EventHandler? ExitRequested;
}

/// <summary>单实例运行：命名互斥量 + 命名管道激活已运行实例。</summary>
public interface ISingleInstanceService : IDisposable
{
    /// <summary>尝试获取唯一实例；false 表示已有实例在运行（此时应通知对方并退出）。</summary>
    bool TryAcquire();

    /// <summary>第二个实例请求激活管理窗口。</summary>
    event EventHandler? ActivationRequested;
}

/// <summary>会话标记：启动时检测并写入 cache/session.lock，正常退出时删除。</summary>
public interface ISessionMarkerService
{
    bool LastSessionCrashed { get; }
    string? PreviousSessionInfo { get; }
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task MarkCleanExitAsync(CancellationToken cancellationToken = default);
}

/// <summary>全局配置（AppSettings 表）读写。</summary>
public interface IAppSettingsService
{
    Task<AppPreferences> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppPreferences preferences, CancellationToken cancellationToken = default);
}

/// <summary>运行时配置（config.json）读写。</summary>
public interface IAppConfigurationService
{
    AppRuntimeConfig Current { get; }
    Task<AppRuntimeConfig> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppRuntimeConfig config, CancellationToken cancellationToken = default);
}

/// <summary>文件日志（Trace / Debug / Info / Warn / Error；级别过滤由 config.json 的 logLevel 控制）。</summary>
public interface IAppLogger
{
    void Trace(string message);
    void Debug(string message);
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}

/// <summary>数据库初始化与架构版本升级。</summary>
public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
```

### 5.5 数据访问仓储接口（`DesktopOrganizer.Core.Interfaces`）

```csharp
public interface IDesktopGroupRepository
{
    Task<IReadOnlyList<DesktopGroup>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<DesktopGroup?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    Task UpsertAsync(DesktopGroup group, CancellationToken cancellationToken = default);
    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}

public interface IDesktopItemRepository
{
    Task<IReadOnlyList<DesktopItem>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DesktopItem>> GetByGroupAsync(string groupId, CancellationToken cancellationToken = default);
    Task<DesktopItem?> GetByFilePathAsync(string filePath, CancellationToken cancellationToken = default);
    Task UpsertAsync(DesktopItem item, CancellationToken cancellationToken = default);
    Task DeleteByFilePathAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>在单个事务中按 groupId 重写一组项目的 SortOrder。</summary>
    Task UpdateSortOrdersAsync(
        string groupId,
        IReadOnlyDictionary<string, int> sortOrderByItemId,
        CancellationToken cancellationToken = default);
}

public interface IWidgetRepository
{
    Task<IReadOnlyList<WidgetInstance>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<WidgetInstance?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    Task UpsertAsync(WidgetInstance widget, CancellationToken cancellationToken = default);
    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}

public interface IAppSettingsRepository
{
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>在单个事务中批量写入多个键值（用于全局配置整体保存与默认值纠正）。</summary>
    Task SetManyAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default);
}
```

### 5.6 壁纸预留接口（`DesktopOrganizer.Wallpapers.Abstractions`）

> **M6 更新**：壁纸模块已在 M6 实现并注册到运行时（`DdwWallpaperProvider`、`WallpaperEngineProvider`、`WallpaperManager`），`NullWallpaperProvider` 空实现已在 M6 评审修复（M6-2）中移除；最新接口与实现见第 8 节。以下为 V1 预留阶段的原始设计，保留作历史记录。

V1 只定义接口与空实现，不注册到运行时、不暴露 UI；`DDW/`、`WallpaperEngine/` 目录先保留为空。

```csharp
namespace DesktopOrganizer.Wallpapers.Abstractions;

public enum WallpaperSource
{
    Ddw,
    WallpaperEngine
}

/// <summary>壁纸条目（对应原方案 7.2 要求的元数据：名称、预览图、类型、路径、来源、是否已安装）。</summary>
public sealed class WallpaperItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? PreviewPath { get; init; }
    /// <summary>DDW / Scene / Video / Web 等。</summary>
    public string Type { get; init; } = string.Empty;
    public string SourcePath { get; init; } = string.Empty;
    public WallpaperSource Source { get; init; }
    public bool IsInstalled { get; init; }
}

/// <summary>壁纸提供者（原方案要求提前预留的 WallpaperProvider 接口）。</summary>
public interface IWallpaperProvider
{
    string Id { get; }
    string DisplayName { get; }
    Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default);
    Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default);
}

/// <summary>V1 空实现：不扫描、不应用任何壁纸。</summary>
public sealed class NullWallpaperProvider : IWallpaperProvider
{
    public string Id => "null";
    public string DisplayName => "未启用";

    public Task<IReadOnlyList<WallpaperItem>> ScanAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<WallpaperItem>>(Array.Empty<WallpaperItem>());

    public Task ApplyAsync(WallpaperItem item, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
```

后续扩展方向（V2 不在 V1 实现）：

- `Ddw/`：`DdwWallpaperProvider` 解析 `.ddw` ZIP 包与 JSON 元数据、按系统时间选择图片，并通过 `IDesktopWallpaper` 设置桌面壁纸。
- `WallpaperEngine/`：`WallpaperEngineProvider` 扫描 `Steam/steamapps/workshop/content/431960/`，读取 `project.json` 与预览图；`ApplyAsync` 调用 `wallpaper64.exe -control openWallpaper -file "<project.json 路径>"`，由外部 Wallpaper Engine 负责播放；不自行解析渲染 `.pkg`。

## 6. 关键规则定义

### 6.1 自动分类规则

对应 `DesktopItemClassifier`，判定顺序与规则如下（扩展名匹配不区分大小写）：

| 优先级 | 分类（`DesktopItemCategory`） | 规则 |
| --- | --- | --- |
| 1 | `Folder`（文件夹） | 桌面项目为文件夹对象时直接归入，不受名称中的扩展名影响 |
| 2 | `Application`（应用程序） | `.exe`、`.lnk`（快捷方式） |
| 3 | `Image`（图片） | `.jpg`、`.jpeg`、`.png`、`.bmp`、`.webp` |
| 4 | `Document`（文档） | `.docx`、`.xlsx`、`.pdf`、`.txt` |
| 5 | `Video`（视频） | `.mp4`、`.avi`、`.mov` |
| 6 | `Other`（其他） | 无法归入以上类别的项目 |

补充约定：

- `.jpeg` 与 `.jpg` 属同一图片格式族，一并归入图片；原方案列出的其他扩展名之外的类型 V1 一律归入 `Other`，不擅自扩充识别清单。
- 系统虚拟图标（`FilePath` 为 `null`，如此电脑、回收站、控制面板）以 `DesktopIconInfo.Key = shell:<PIDL 十六进制>` 作为稳定标识参与分类、自动整理、拖入分组与随分组移动（2026-12-21 修订，原 D-3 为不参与）；无扩展名，按 `IsFolder` 归入文件夹类（回收站 / 此电脑）或其他类（控制面板等）。
- 自动整理只处理未分组项目；目标分组按 `TargetGroupName`（分类中文名：`应用程序`、`图片`、`文档`、`视频`、`文件夹`、`其他`）复用或创建（待确认项 D-1）。
- 自动整理只更新 `DesktopItems` 归属与图标显示位置，不移动、不重命名、不删除源文件。

### 6.2 分组归属判定与排序规则

对应 `GroupHitTester` 与 `GroupIconGridLayout`：

1. **分组内容区**：分组面板矩形去掉顶部标题栏（高 36 px）后的区域。
2. **判定点**：桌面图标单元的中心点 `(X + Width / 2, Y + Height / 2)`。
3. **候选分组**：仅 `IsCollapsed == false`、当前可见且位于同一显示器的分组参与判定。
4. **重叠处理**：多个分组内容区同时包含判定点时，按面板 Z 序从上到下取第一个命中。
5. **归属结果**：
   - 命中某分组 → 归属该分组（写入或更新 `DesktopItems`）；
   - 未命中任何分组 → 从原分组移除（删除记录），图标保持原生桌面自由位置。
6. **组内排序**：图标进入分组或组内拖动结束后，按图标位置「从上到下、从左到右」排序（Y 升序；Y 相同按 X 升序），依次编号 `SortOrder = 0..n-1`。
7. **组内排布**：按 `SortOrder` 从内容区左上角开始逐行填充网格，单元格位置由 `GroupIconGridLayout` 计算。
8. **折叠分组**（按 D-9 / D-11）：只显示标题栏，组内图标由 `DesktopLayoutCoordinator` 移回桌面自由区（非隐藏，归属记录保留），不接收新图标拖入，不参与归属判定；展开时按归属与 `SortOrder` 移回分组内容区。
9. **锁定分组**：只禁止移动 / 调整分组位置尺寸，不影响图标正常归入 / 移出。

### 6.3 网格与面板布局常量（初版基线）

集中定义在 `GroupGridMetrics`（`Core.Services`），M3 视觉验收时可微调数值，不改变数据结构与接口：

| 常量 | 值 | 说明 |
| --- | --- | --- |
| `TitleBarHeight` | 36 px | 分组标题栏高度（折叠时面板高度） |
| `ContentPadding` | 12 px | 内容区四周边距 |
| `IconCellWidth` | 88 px | 图标单元格宽 |
| `IconCellHeight` | 96 px | 图标单元格高 |
| `MinGroupWidth` | 112 px | `IconCellWidth + 2 × ContentPadding` |
| `MinGroupHeight` | 156 px | `TitleBarHeight + IconCellHeight + 2 × ContentPadding` |
| `DefaultGroupWidth` | 320 px | 新建 / 首次启动默认分组宽 |
| `DefaultGroupHeight` | 360 px | 新建 / 首次启动默认分组高 |

图标位置计算公式（相对所属显示器左上角，物理像素）：

```text
contentLeft = group.X + ContentPadding
contentTop  = group.Y + TitleBarHeight + ContentPadding
column      = index % columns
row         = index / columns
cellLeft    = contentLeft + column * IconCellWidth
cellTop     = contentTop  + row    * IconCellHeight
where columns = max(1, (group.Width - 2 * ContentPadding) / IconCellWidth)
```

### 6.4 小组件 SettingsJson 契约

所有组件配置使用 `System.Text.Json` 序列化，属性名 camelCase；解析时忽略未知属性，缺失字段取默认值，非法值（如超范围透明度）回退默认值并记录日志；JSON 无法解析时整体回退默认配置。

**通用外观字段（三种组件均支持）**

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `fontSize` | number | 按组件类型（见下） | 字体大小（逻辑像素 / DIP） |
| `fontColor` | string `#RRGGBB` | `#FFFFFF` | 字体 / 前景颜色 |
| `backgroundOpacity` | number 0.0–1.0 | 按组件类型（见下） | 背景透明度（对应原方案「透明度设置」） |

**数字时钟（`DigitalClock`）** —— 默认尺寸 `320 × 120`

```json
{
  "use24Hour": true,
  "showDate": true,
  "showWeekday": true,
  "fontSize": 48,
  "fontColor": "#FFFFFF",
  "backgroundOpacity": 0.35
}
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `use24Hour` | bool | `true` | 12 / 24 小时制 |
| `showDate` | bool | `true` | 显示 / 隐藏日期 |
| `showWeekday` | bool | `true` | 显示 / 隐藏星期 |

**模拟时钟（`AnalogClock`）** —— 默认尺寸 `220 × 220`

```json
{
  "showDate": false,
  "showWeekday": false,
  "fontSize": 14,
  "fontColor": "#FFFFFF",
  "backgroundOpacity": 0.25
}
```

模拟表盘固定 12 小时制，不含 `use24Hour`；`showDate` / `showWeekday` 控制表盘下方日期 / 星期文字。

**桌面日历（`Calendar`）** —— 默认尺寸 `320 × 320`

```json
{
  "weekStartDay": "Monday",
  "fontSize": 14,
  "fontColor": "#FFFFFF",
  "backgroundOpacity": 0.45
}
```

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `weekStartDay` | string（`Sunday` / `Monday`） | `Monday` | 星期起始日（对应原方案「周日或周一」） |

日历的「当前显示月份」「选中日期」属于运行时视图状态，不写入 `SettingsJson`，重启后回到当前月份 / 当天。

### 6.5 首次启动默认数据

| 数据 | 默认值 |
| --- | --- |
| 默认分组 | `常用软件`、`工作文件`、`文件夹`、`临时文件` 共 4 个，`SortOrder` 依次为 0–3，`IsCollapsed = false`、`IsLocked = false` |
| 默认分组尺寸 | `320 × 360` px（见 6.3）；按主显示器工作区右侧自上而下排列，距工作区右 / 上边缘 24 px，分组间距 16 px；若底部超出工作区，向左换列（具体坐标在 M2/M3 实现时固化到测试基线） |
| 默认分组外观 | 深色主题背景色 `#1F2A37`、透明度 `0.60`；浅色主题 `#FFFFFF`、透明度 `0.60` |
| 默认小组件 | 无（由用户在管理中心添加） |
| 默认 `AppSettings` | 按 4.4 表默认值写入 |
| 默认 `config.json` | 按 4.5 默认值生成 |

### 6.6 托盘菜单与事件契约

| 菜单项（从上到下） | `ITrayService` 事件 | 行为 | 生效里程碑 |
| --- | --- | --- | --- |
| 打开管理中心 | `OpenCenterRequested` | 显示并激活主管理窗口；已打开时置于前台 | M1 |
| 显示全部桌面组件 | `ShowAllWidgetsRequested` | `IWidgetManager.ShowAllAsync()`，`AppSettings.widgetsVisible = true` | M4（M1 空操作占位） |
| 隐藏全部桌面组件 | `HideAllWidgetsRequested` | `IWidgetManager.HideAllAsync()`，`widgetsVisible = false` | M4（M1 空操作占位） |
| 锁定桌面布局 | `ToggleLayoutLockedRequested` | 切换 `AppSettings.layoutLocked`，同步锁定全部分组与组件，更新菜单勾选 | M3/M4（M1 仅保存配置） |
| 设置 | `SettingsRequested` | 打开管理中心并切换到「通用设置」页 | M1 |
| 检查更新 | `CheckUpdateRequested` | 按待确认项 D-4 执行（默认显示当前版本并打开 GitHub Releases 页面） | M1 |
| 退出软件 | `ExitRequested` | 有序退出：保存布局与设置 → 释放托盘与桌面层 → 释放单实例锁 → 退出进程 | M1 |

窗口与进程约定：关闭主管理窗口 = 隐藏窗口，不退出进程；仅托盘「退出软件」或通用设置页的「退出软件」按钮真正退出。

### 6.7 管理窗口页面与服务对应

| 导航页 | 页面内容 | 主要依赖 | 生效里程碑 |
| --- | --- | --- | --- |
| 桌面整理 | 分组列表（名称 / 图标数 / 锁定 / 折叠 / 可见）、新建 / 重命名 / 删除、锁定 / 折叠切换、自动整理（预览窗口）、隐藏全部分组 / 显示全部分组 | `IDesktopGroupService`、`IAutoOrganizeService` | M3 |
| 小组件 | 添加组件（数字时钟 / 模拟时钟 / 桌面日历）、组件列表、各组件设置（12/24 小时制、显示日期、显示星期、字体大小 / 颜色、背景透明度、星期起始日）、显示 / 隐藏 / 锁定 / 删除 | `IWidgetManager`、`IWidgetRepository` | M4 |
| 外观设置 | 主题（深色 / 浅色 / 跟随系统）、分组背景颜色、分组透明度 | `IDesktopGroupService`、`IAppSettingsService` | M3 |
| 通用设置 | 开机启动、语言（V1 简体中文）、退出软件、版本信息与检查更新 | `IAutoStartService`、`IAppSettingsService`、`IAppConfigurationService` | M1 / M5 |

### 6.8 布局保存、恢复与异常会话

- **保存时机**：分组移动 / 缩放结束、分组外观 / 折叠 / 锁定变化、图标归入 / 移出 / 排序结束、组件移动 / 缩放 / 配置变更 / 显示隐藏 / 锁定变化、退出软件前。
- **会话标记**：由 `ISessionMarkerService`（实现 `FileSessionMarkerService`）在启动获取单实例后检测并写入 `%AppData%\DesktopOrganizer\cache\session.lock`（JSON 内容：`processId`、`startedAt`）；正常退出时删除；致命异常退出时不删除，保留异常标记。
- **异常恢复**：下次启动检测到 `session.lock` 残留 → `ILayoutService.LastSessionCrashed = true` 并记录日志 → 执行 `CleanupAbnormalSessionAsync()`：删除残留锁、重新初始化桌面层、以数据库为准重新对账桌面图标并恢复分组面板与组件（不修改用户文件、不删除有效归属记录）→ 正常进入主流程。
- **恢复原则**：数据库是唯一事实来源；桌面图标实际位置以 Shell 查询结果为准，与数据库不一致时以数据库归属重新排布。

### 6.9 单实例激活约定

- 互斥量名称：`Local\DesktopOrganizer.SingleInstance`（当前用户会话内唯一）。
- 激活管道名称：`DesktopOrganizer.Activation`。
- 第二个实例连接管道发送 `activate` 后退出；第一个实例收到后触发 `ISingleInstanceService.ActivationRequested`，由 `App` 显示并激活主管理窗口。

### 6.10 壁纸模块预留说明

> **M6 更新**：壁纸模块已在 M6 启用，见第 8 节；`NullWallpaperProvider` 已移除。以下为 V1 预留阶段的原始约定。

- V1 只创建 `DesktopOrganizer.Wallpapers` 工程，包含 `Abstractions/IWallpaperProvider.cs`、`NullWallpaperProvider`，以及空的 `DDW/`、`WallpaperEngine/` 目录。
- V1 不在 `App` 中注册任何 `IWallpaperProvider` 实现，不显示壁纸相关菜单或页面，不引用 Wallpaper Engine 可执行文件，不访问 Steam 目录。
- 后续扩展只新增 Provider 实现与对应 UI，不修改 `DesktopOrganizer.Core` 的分组、组件与存储结构。

## 7. 接口与实现落点对照

| 抽象 | 实现类（规划） | 工程 / 目录 | 里程碑 |
| --- | --- | --- | --- |
| `IDesktopWidget` | `DigitalClockWidget`、`AnalogClockWidget`、`CalendarWidget`（M4 已实现） | `Widgets/Clock`、`Widgets/Calendar` | M4 |
| `IWidgetFactory` | `DigitalClockWidgetFactory`、`AnalogClockWidgetFactory`、`CalendarWidgetFactory`（M4 已实现） | `Widgets/Clock`、`Widgets/Calendar` | M4 |
| `IWidgetManager` | `WidgetManager`（M4 已实现；扩展 `UpdateSettingsAsync` / `SetGlobalLayoutLocked`） | `Widgets/WidgetManager` | M4 |
| 组件窗口宿主 | `WidgetHost` + `WidgetWindow`（M4 已实现） | `Widgets/WidgetHost` | M4 |
| `IDesktopGroupService` | `DesktopGroupService`（已实现） | `Core/Services` | M2 / M3 |
| `IDesktopItemService` | `DesktopItemService`（已实现） | `Core/Services` | M2 / M3 |
| 首次启动默认分组 | `DefaultGroupInitializer`（M3.1 已实现：4 个默认分组 + `defaultGroupsInitialized` 标记） | `Core/Services` | M3 |
| `IAutoOrganizeService` | `AutoOrganizeService`（M3.6 已实现：预览 / 确认归类） | `Core/Services` | M3 |
| `ILayoutService` | `LayoutService`（M2 采用即时写库 + 会话标记，统一布局保存接口在 M4 组件加入后实现） | `Core/Services` | M4 / M5 |
| 纯规则 | `DesktopItemClassifier`、`GroupHitTester`、`GroupIconGridLayout`、`DesktopFreeSlotFinder`（M3.3 折叠自由区落点）、`GroupNameValidator`、`GroupGridMetrics` | `Core/Services` | M2 / M3 |
| `IDesktopIconHost` | `ShellDesktopIconHost`（已实现核心） | `Desktop/ShellIntegration` | M2 |
| `IShellFileService` | `ShellFileService`（M3.7 已实现：打开 / 定位 / 重命名 / 删除到回收站） | `Desktop/ShellIntegration` | M3 |
| `IDesktopGroupPanelHost` | `WpfDesktopGroupPanelHost`（A′ 镂空覆盖层，已实现核心；M3.1 标题栏右键菜单；M3.2 标题栏拖动 / 边缘缩放 / 锁定禁止） | `Desktop/DesktopHost` | M2 / M3 |
| 分组面板 / 图标同步 | `DesktopLayoutCoordinator`（已实现 M2.3–M2.5 核心、M3.1 分组生命周期操作、M3.2 位置尺寸持久化与重排、M3.3 D-9 折叠释放 / 展开收回） | `Desktop/DesktopGroups`、`Desktop/DesktopItems` | M2 / M3 |
| `IDesktopFileMonitor` | `DesktopFileMonitor` | `Infrastructure/Windows` | M2 |
| `IMonitorService` | `MonitorService`（已实现） | `Infrastructure/Windows` | M2 |
| `IAutoStartService` | `RegistryAutoStartService`（M5.1 已实现：HKCU Run 项读写；`--autostart` 静默启动） | `Infrastructure/Windows` | M5 |
| `ITrayService` | `ShellTrayService` | `Infrastructure/Windows` | M1 |
| `ISingleInstanceService` | `MutexSingleInstanceService` | `Infrastructure/Windows` | M1 |
| `IAppSettingsService` | `AppSettingsService` | `Core/Services`（使用 `IAppSettingsRepository`） | M1 |
| `IAppConfigurationService` | `JsonAppConfigurationService` | `Infrastructure/Configuration` | M1 |
| `ISessionMarkerService` | `FileSessionMarkerService` | `Infrastructure/Configuration` | M1（M2 前置） |
| `IAppLogger` | `FileLogger` | `Infrastructure/Logging` | M1 |
| `IDatabaseInitializer` | `SqliteDatabaseInitializer` | `Infrastructure/Database` | M1 |
| 4 个仓储接口 | `SqliteDesktopGroupRepository` 等 | `Infrastructure/Database` | M1 |
| `IWallpaperProvider` | `DdwWallpaperProvider`、`WallpaperEngineProvider`（M6 已实现；`NullWallpaperProvider` 空实现已在 M6 评审修复中移除） | `Wallpapers/Abstractions`、`Wallpapers/Ddw`、`Wallpapers/WallpaperEngine` | M1 占位 / M6 |
| `IDesktopWallpaperService` | `WindowsDesktopWallpaperService`（M6：`IDesktopWallpaper` COM + `SystemParametersInfo` 回退） | `Wallpapers/Windows` | M6 |
| 壁纸管理器 | `WallpaperManager`（M6：DDW 状态持久化、启动恢复、定时切换、删除） | `Wallpapers` | M6 |

---

## 8. M6 壁纸模块接口（v1.1.0）

| 组件 | 位置 | 说明 |
| --- | --- | --- |
| `WallpaperItem` / `IWallpaperProvider` | `src/DesktopOrganizer.Wallpapers/Abstractions/IWallpaperProvider.cs` | 壁纸资源模型（`Id`、`Name`、`PreviewPath`、`Description`、`Type`、`SourcePath`、`Source`、`IsInstalled`）；提供者扫描 / 应用接口 |
| `IDesktopWallpaperService` | `src/DesktopOrganizer.Wallpapers/Abstractions/IDesktopWallpaperService.cs` | `SetWallpaper(imagePath, monitorId)` / `GetWallpaper(monitorId)`，`monitorId=null` 表示全部显示器 |
| `DdwThemeParser` / `DdwTimeSelector` | `src/DesktopOrganizer.Wallpapers/Ddw/` | 解析 `.ddw`（ZIP + JSON + 通配图片）；按本地固定时段选图并计算下次切换时间（日出 06–09、白天 09–17、日落 17–19、夜间 19–06） |
| `DdwWallpaperProvider` | `src/DesktopOrganizer.Wallpapers/Ddw/DdwWallpaperProvider.cs` | 导入 / 扫描 / 应用（按时间提取图片并设置桌面）/ 删除本地 DDW 主题库 |
| `WallpaperEngineScanner` / `WallpaperEngineProvider` | `src/DesktopOrganizer.Wallpapers/WallpaperEngine/` | 定位 Steam 库并扫描 `steamapps/workshop/content/431960` 下 `project.json`；预览图路径经归一化校验必须位于资源目录内（M6-1）；应用时调用 `wallpaper64.exe -control openWallpaper -file "<project.json>"` |
| `WallpaperManager` | `src/DesktopOrganizer.Wallpapers/WallpaperManager.cs` | 聚合两类提供者；状态持久化 `wallpapers/state.json`；DDW 启动恢复与定时切换（`Timer`） |
| 本地存储 | `%AppData%\DesktopOrganizer\` | `wallpapers/ddw/`（DDW 主题库：支持平铺 `.ddw`、子文件夹内 `.ddw`、解压后的 `theme.json` 主题文件夹，递归扫描）、`wallpapers/wallpaper-engine/`（本地 Wallpaper Engine 壁纸库：每张壁纸一个文件夹，内含 `project.json`，与 Steam 创意工坊合并扫描且本地优先）、`wallpapers/state.json`（当前激活壁纸）、`cache/wallpapers/ddw/`（预览与当前提取图片） |
