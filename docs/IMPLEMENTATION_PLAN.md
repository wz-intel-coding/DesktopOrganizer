# Desktop Organizer 实现方案与里程碑计划

> 依据：仓库根目录 [`桌面整理开发.pdf`](../桌面整理开发.pdf)（需求与 ChatGPT 设计方案）
> 配套文档：[接口与数据设计](INTERFACES.md)
> 文档状态：方案设计完成，尚未开始编码
> 更新日期：2026-12-19

## 1. 文档目的

把原设计方案中的 6 个开发阶段落实为可执行的任务清单、实施顺序、验收标准与风险控制，作为后续每个里程碑开发与验收的统一依据。

本文**不新增产品范围**：所有功能项均来自原设计方案。原方案未明确到代码层面的部分，在文中以 **【设计决策】** 标出，统一汇总在第 8 节「待确认的实现级决策」，确认后再落地。接口名称、数据结构与数据库字段见 [INTERFACES.md](INTERFACES.md)。

## 2. 总体约束与开发原则

1. **范围冻结**：第一版只实现原方案确定的 13 项必须完成的功能（见第 2.1 节）。云同步、账号登录、AI 功能、天气服务、壁纸商店、Wallpaper Engine 渲染引擎、复杂日程管理、任务栏修改均明确不做；开发中产生的新想法只记录到 M6 待办，不插入 V1。
2. **先验证、后开发**：M2 开始先完成原方案要求的 5 项底层技术验证（见 M2.0）。全部通过后再开发正式的分组功能；若原生桌面集成在目标 Windows 版本上无法稳定满足要求，按原方案切换到方案 B（自建桌面显示层），立即停止并上报，经评审确认后修订计划，不做未经评审的混合方案或脆弱 Hack。
3. **底层与业务隔离**：桌面 Shell 交互、窗口层级、Win32/COM 调用只出现在 `DesktopOrganizer.Desktop` 与 `DesktopOrganizer.Infrastructure.Windows`；分组业务逻辑（`Core`）只依赖抽象接口，不依赖某一种桌面窗口实现，为将来切换方案 B 保留可能。
4. **现代 Shell 接口**：桌面图标与位置操作使用 `IShellView`、`IFolderView`、`IShellFolder` 等现代 Shell 接口，不使用 `FindWindow + SysListView32 + LVM_*` 消息方式修改桌面图标位置。
5. **不移动、不破坏用户文件**：分组与自动整理只修改「显示与归属」，文件始终保留在原路径；删除走 Windows 回收站；软件异常退出不得破坏 Windows 原生桌面。
6. **里程碑门禁**：每个里程碑必须同时满足以下条件才能进入下一阶段：
   - 功能验收清单全部通过（逐项人工验证并记录）；
   - `dotnet build DesktopOrganizer.slnx` 零错误、零新增警告；
   - 对应用户界面修改必须在交付前自行运行验证，确认无显示异常；
   - 文档与代码保持一致（README / 本计划 / 接口设计）。
7. **性能优先**：组件长期后台运行。采用事件驱动、低频刷新；时钟不逐帧刷新，日历不每秒重绘；布局写库按操作结束时机合并写入。
8. **界面风格**：简洁、流畅、清晰，不做复杂动画；技术感主题，背景色适中、层次分明。分组面板内容区必须支持点击穿透，不干扰原生图标操作。

### 2.1 第一版必须完成的 13 项功能（验收总清单）

| 序号 | 功能 | 所属里程碑 |
| --- | --- | --- |
| 1 | 桌面分组管理 | M2 / M3 |
| 2 | 图标分类和排序 | M3 |
| 3 | 数字时钟 | M4 |
| 4 | 模拟时钟 | M4 |
| 5 | 桌面日历 | M4 |
| 6 | 透明度设置 | M3 / M4 |
| 7 | 系统托盘 | M1 |
| 8 | 多显示器支持 | M2 / M5 |
| 9 | 桌面图标拖拽 | M2 / M3 |
| 10 | 桌面文件操作 | M3（基于原生桌面能力验证） |
| 11 | 小组件自由摆放 | M4 |
| 12 | 布局自动保存 | M1 / M2 / M4 / M5 |
| 13 | 开机启动 | M5 |

## 3. 目标工程结构

按原方案推荐的项目目录结构，将解决方案拆分为 6 个源码工程与 3 个测试工程：

```text
DesktopOrganizer/
├── DesktopOrganizer.slnx
├── src/
│   ├── DesktopOrganizer.App/
│   ├── DesktopOrganizer.Core/
│   ├── DesktopOrganizer.Desktop/
│   ├── DesktopOrganizer.Widgets/
│   ├── DesktopOrganizer.Infrastructure/
│   └── DesktopOrganizer.Wallpapers/
├── tests/
│   ├── Core.Tests/
│   ├── Desktop.Tests/
│   └── Widgets.Tests/
└── installer/
```

| 工程 | 目标框架 | 职责 | 允许引用 |
| --- | --- | --- | --- |
| `DesktopOrganizer.App` | `net10.0-windows`（`UseWPF`） | 应用入口、组合根、主管理窗口、Views / ViewModels / Resources / Styles | Core、Desktop、Widgets、Infrastructure、Wallpapers |
| `DesktopOrganizer.Core` | `net10.0` | 领域模型、接口、纯业务规则与服务（分组、归类、布局规则、设置服务） | 无其他项目（不引用 WPF / Win32 / SQLite） |
| `DesktopOrganizer.Desktop` | `net10.0-windows`（`UseWPF`） | 桌面分组显示层、桌面图标同步、Shell COM 集成 | Core（视图层可使用 Infrastructure 提供的抽象） |
| `DesktopOrganizer.Widgets` | `net10.0-windows`（`UseWPF`） | 数字时钟、模拟时钟、桌面日历、组件宿主与管理 | Core |
| `DesktopOrganizer.Infrastructure` | `net10.0-windows` | SQLite 数据库、JSON 配置、日志、Windows 系统能力（单实例、托盘、文件监控、显示器、开机启动） | Core |
| `DesktopOrganizer.Wallpapers` | `net10.0` | 未来壁纸扩展：**V1 只建立接口和空实现** | Core |
| `tests/Core.Tests` | `net10.0-windows` | Core 领域规则与服务、数据访问与配置单元测试 | Core、Infrastructure |
| `tests/Desktop.Tests` | `net10.0-windows` | 桌面布局、坐标换算、同步逻辑单元测试 | Core、Desktop |
| `tests/Widgets.Tests` | `net10.0-windows` | 日历网格、时钟格式、组件配置单元测试 | Core、Widgets |

依赖规则：

- `App` 是唯一组合根，负责创建实现类并完成装配（原方案技术栈未引入额外 DI 框架，采用构造函数注入 + `App.xaml.cs` 手工装配）。
- `Core` 不引用任何 UI 或平台具体实现；坐标等值类型使用 `Core.Models` 中的 `PixelPoint` / `PixelRect`，不引用 WPF 类型。
- `Desktop`、`Widgets` 中除视图（XAML 窗口）外，业务规则尽量下沉到 `Core.Services` 的纯函数，便于单元测试。
- `Wallpapers` 在 V1 中仅含 `Abstractions/` 接口与空实现，以及空的 `DDW/`、`WallpaperEngine/` 目录，不注册到运行时、不提供任何 UI 入口。

> 现状说明：M1（`m1-base-framework`）、M2（`m2-desktop-integration`）、M3（`m3-desktop-management`）均已完成并合并至 `main`；`DesktopOrganizer.slnx` 包含 6 个源码工程与 3 个测试工程；M3 评审缺陷修复后累计 `Core.Tests` 57 + `Desktop.Tests` 34 = 91 项测试；M4 小组件功能已完成并合并 `main`、打标签 `m4-widgets`（`Widgets.Tests` 12 + `Core.Tests` 57 + `Desktop.Tests` 34 = **103 项全部通过**，构建 0 错误 0 警告）。下一阶段进入 M5（完善和发布）。

## 4. 里程碑总览

| 里程碑 | 对应原方案阶段 | 名称 | 优先级 | 前置里程碑 | 状态 |
| --- | --- | --- | --- | --- | --- |
| M0 | — | 方案设计与文档 | — | — | 已完成 |
| M1 | 阶段一 | 项目基础框架 | 高 | M0 | 已完成（`m1-base-framework`） |
| M2 | 阶段二 | Windows 桌面集成（含 M2.0 技术验证门禁） | **最高** | M1 | 已完成（`m2-desktop-integration`）；多显示器 / Win10 真机验证作为环境限制项经用户 2026-12-19 确认接受 |
| M3 | 阶段三 | 桌面管理功能 | 高 | M2 | 已完成（`m3-desktop-management`） |
| M4 | 阶段四 | 小组件功能 | 高 | M3 | 已完成（`m4-widgets`） |
| M5 | 阶段五 | 完善和发布 | 高 | M3、M4 | 已完成并发布 `v1.0.0`（2026-12-21）：M5.1–M5.7 全部实现；安装包 `DesktopOrganizer-Setup-1.0.0.exe` 通过本机单屏及 Win10 虚拟机安装 / 启动 / 卸载实测；自动整理面板扩展、虚拟图标（回收站）参与整理 / 随分组移动、拖动分组框图标实时跟随已实现；Win11 主机外接显示器双屏启动、跨屏拖动实时跟随、副屏 100% 网格、副屏断开迁移与恢复、分辨率钳制均实测通过（修复 4 个多屏缺陷）；切换主显示器、动态缩放比例、锁屏唤醒、UAC、其它桌面工具共存等作为已知未验证环境项记录 |
| M6 | 阶段六 | 壁纸扩展（v1.1.0） | 后续 | M5 | 已完成并发布 `v1.1.0`（2026-12-21）：M6.1 DDW 动态壁纸、M6.2 Wallpaper Engine 本地资源管理已实现并接入「壁纸」管理页，统一本地壁纸库目录（`wallpapers\ddw` 支持平铺 `.ddw` / 子文件夹 `.ddw` / 解压后的 `theme.json` 主题文件夹；`wallpapers\wallpaper-engine` 支持本地 Wallpaper Engine 壁纸文件夹并与 Steam 创意工坊合并扫描），新增 25 项 Wallpapers.Tests（全量 148 项通过）；已用真实 DDW 主题（Big Sur #1、Dynamic 7、Peak）与本地 Wallpaper Engine 创意工坊 95 个资源实测；已合并 `main`、打附注标签 `v1.1.0` 并创建 GitHub Release（`DesktopOrganizer-Setup-1.1.0.exe`）；M6 评审缺陷 M6-1~M6-4 已修复并合并 `main`、打附注标签 `v1.1.1` 并创建 GitHub Release（全量 150 项测试通过，`DesktopOrganizer-Setup-1.1.1.exe`）；M6.3 其他小组件待后续 |

里程碑完成后在 `main` 分支打标签：`m1-base-framework`、`m2-desktop-integration`、`m3-desktop-management`、`m4-widgets`、`m5-release`、`v1.0.0`、`v1.0.1`、`v1.1.0`、`v1.1.1`。

---

## 5. 各里程碑详细步骤

### M1 项目基础框架

**对应原方案**：阶段一 —— 创建 C# WPF 项目、搭建 MVVM 架构、创建软件主窗口、实现系统托盘、实现单实例运行、实现 SQLite 数据库、完成后台常驻机制。
**验收目标（原方案）**：软件能正常启动、退出、后台运行、保存配置。

#### M1.1 解决方案与工程骨架

1. 按第 3 节建立 6 个 `src` 工程与 3 个 `tests` 工程，配置目标框架与项目引用。
2. 将根目录脚手架迁移到 `src/DesktopOrganizer.App/`（`App.xaml`、`MainWindow.xaml`、`App.xaml.cs`、`AssemblyInfo.cs`），删除根目录旧文件，更新 `DesktopOrganizer.slnx`。
3. 添加 NuGet 依赖：
   - `DesktopOrganizer.App`：`CommunityToolkit.Mvvm`
   - `DesktopOrganizer.Infrastructure`：`Microsoft.Data.Sqlite`
   - 测试工程：单元测试框架（待确认项 D-7，建议 xUnit）
   - 不引入其他 UI 框架、DI 容器或网络库。
4. 添加 `app.manifest`：声明 `PerMonitorV2` DPI 感知、`asInvoker` 权限（不需要管理员权限），为 M2 多显示器与 DPI 适配打基础。
5. 建立全局构建基线：`dotnet build DesktopOrganizer.slnx` 0 错误、0 警告。

#### M1.2 本地数据存储（SQLite + JSON + 日志）

1. 实现 `%AppData%\DesktopOrganizer\` 目录初始化：`desktop.db`、`config.json`、`logs/`、`cache/`。
2. 使用 `Microsoft.Data.Sqlite` 建立连接工厂与数据库初始化器：开启 `PRAGMA foreign_keys = ON`，按 [INTERFACES.md 第 4 节](INTERFACES.md#4-数据库设计) 创建 4 张表，`PRAGMA user_version = 1` 作为架构版本号。
3. 实现 4 个仓储：`IDesktopGroupRepository`、`IDesktopItemRepository`、`IWidgetRepository`、`IAppSettingsRepository`。
4. 实现 `config.json` 的读写与默认值生成（日志级别、日志保留天数）。
5. 实现文件日志（写入 `logs/`，按天滚动、保留天数由 `config.json` 控制），提供 `IAppLogger`。
6. 备好数据库异常兜底策略：初始化失败时记录日志并给出明确提示，不带着损坏的数据库继续运行。

#### M1.3 MVVM 基础

1. ViewModel 继承 `ObservableObject` / 使用 `[ObservableProperty]`、`[RelayCommand]`（CommunityToolkit.Mvvm）。
2. 建立页面导航约定：主管理窗口左侧导航对应 4 个页面 ViewModel（桌面整理、小组件、外观设置、通用设置），右侧为 `ContentControl` 承载当前页面。
3. 在 `App.xaml.cs` 中完成组合根装配：路径 → 配置 → 日志 → 数据库 → 仓储 → 服务 → ViewModel → 主窗口。

#### M1.4 主管理窗口

1. 实现主管理窗口布局：左侧导航（桌面整理 / 小组件 / 外观设置 / 通用设置）+ 右侧内容区，风格简洁、层次清晰。
2. 4 个页面先建立带标题的占位视图，具体内容分别在 M3（桌面整理、外观设置）与 M4（小组件）实现；通用设置页在 M1 先显示版本号与占位项。
3. **关闭管理窗口不等于退出软件**：`Closing` 时取消关闭并隐藏窗口，后台继续运行。
4. 窗口再次打开时恢复上次位置与大小（窗口位置属于本地界面状态，随 `config.json` 保存）。

#### M1.5 系统托盘

1. 使用 Win32 `Shell_NotifyIcon` 封装托盘图标（`ITrayService`），常驻通知区域。
2. 左键单击 / 双击托盘图标：打开或激活管理窗口（若已最小化则恢复）。
3. 右键菜单严格按原方案实现，顺序如下：

   ```text
   打开管理中心
   显示全部桌面组件
   隐藏全部桌面组件
   锁定桌面布局
   ─────────────
   设置
   检查更新
   退出软件
   ```

4. 菜单项在 M1 即完成事件接线；依赖后续里程碑的行为按以下约定先行占位：
   - 显示 / 隐藏全部桌面组件：M4 接入组件管理器（M1 阶段为空操作，菜单可点击不报错）。
   - 锁定桌面布局：M3/M4 接入分组与组件锁定（M1 阶段保存 `layoutLocked` 配置并同步勾选状态）。
   - 设置：打开管理中心并切换到「通用设置」页。
   - 检查更新：按待确认项 D-4 执行（默认 V1 仅显示当前版本并打开 GitHub Releases 页面，不做后台自动更新）。
5. **只有点击「退出软件」才真正关闭后台进程**。

#### M1.6 单实例运行

1. 使用命名互斥量保证只存在一个进程实例。
2. 第二次启动时通过命名管道通知已运行实例激活管理窗口，随后新进程立即退出。

#### M1.7 后台常驻机制与退出

1. `Application.ShutdownMode = OnExplicitShutdown`：关闭窗口只隐藏，不退出。
2. 托盘「退出软件」执行有序退出流程：保存布局与设置 → 释放托盘图标 → 释放桌面层资源（M2 起）→ 释放单实例锁 → 正常退出进程。
3. 启动与退出写日志，确保退出后无残留进程。

#### M1.8 配置读写

1. 按 [INTERFACES.md 第 4.4 节](INTERFACES.md#44-appsettings-键约定) 实现 `IAppSettingsService`，`AppSettings` 表使用键值对保存全局配置，默认键：`autoStart`、`theme`、`language`、`displayMode`、`layoutLocked`、`widgetsVisible`、`groupsVisible`。
2. 首次启动写入默认值；读取到缺失或非法值时回退默认值并记录日志。

#### M1.9 测试与 M1 验收

单元测试（`tests/Core.Tests`）：

- 数据库初始化后 4 张表存在、`user_version = 1`；
- 各仓储增删改查与级联行为（删除分组级联删除其下 `DesktopItems`）；
- `AppSettings` 读写往返与非法值回退；
- `config.json` 首次生成与读写往返。

**M1 验收清单**：

- [ ] `dotnet build DesktopOrganizer.slnx` 0 错误、0 新增警告
- [ ] 首次启动自动创建 `%AppData%\DesktopOrganizer\` 下 `desktop.db`、`config.json`、`logs/`、`cache/`
- [ ] 主管理窗口正常显示，左侧 4 个导航页可切换，界面无显示异常
- [ ] 点击关闭按钮后窗口隐藏，进程仍在运行，托盘图标存在
- [ ] 通过托盘「打开管理中心」或左键单击可重新打开窗口
- [ ] 重复双击程序不会产生第二个进程；第二次启动会唤起已打开的管理窗口
- [ ] 修改通用设置中的配置并重启后，配置仍然保留
- [ ] 点击托盘「退出软件」后进程完全退出，托盘图标消失
- [ ] 日志文件正常记录启动、配置、退出等信息
- [ ] 托盘右键菜单 7 项完整且顺序一致

#### M1 实现落点与自测记录（2026-12-19，分支 `feature/m1-foundation`）

实现落点：

- `src/DesktopOrganizer.App/`：`App.xaml.cs` 组合根与生命周期、`MainWindow.xaml`、`Views/` 4 个占位页面、`ViewModels/`（MVVM + CommunityToolkit.Mvvm）、`Styles/Theme.xaml`（深色技术感主题）、`app.manifest`（PerMonitorV2、`asInvoker`）、`AppInfo.cs`（版本 `0.1.0`）。
- `src/DesktopOrganizer.Core/`：`Models/`、`Interfaces/`（接口与 [INTERFACES.md](INTERFACES.md) 一致）、`Services/AppSettingsService.cs` 与 `AppSettingsKeys.cs`。
- `src/DesktopOrganizer.Infrastructure/`：
  - `Database/`：`SqliteConnectionFactory`、`SqliteDatabaseInitializer`（4 张表、`user_version = 1`）、4 个 SQLite 仓储；
  - `Configuration/`：`AppPaths`、`JsonAppConfigurationService`（缺失生成默认、损坏备份到 `cache/` 并回退）；
  - `Logging/`：`FileLogger`（按天滚动、保留天数清理、级别过滤）；
  - `Windows/`：`MutexSingleInstanceService`（命名互斥量 + 命名管道激活）、`ShellTrayService`（Win32 `Shell_NotifyIcon` + 隐藏消息窗口 + 原生右键菜单）。
- `src/DesktopOrganizer.Wallpapers/`：`Abstractions/IWallpaperProvider.cs`、`NullWallpaperProvider`（空实现，V1 不启用）。
- `src/DesktopOrganizer.Desktop/`、`src/DesktopOrganizer.Widgets/`：按规划目录建立空目录（`.gitkeep`），待 M2 / M4 实现。
- `tests/Core.Tests/`：数据库初始化、仓储 CRUD / 外键级联 / 路径大小写、`AppSettings` 读写与非法值回退、`config.json` 读写 / 损坏回退、文件日志、会话标记等 26 个单元测试。

评审问题修复（依据 [M1_REVIEW.md](M1_REVIEW.md)，2026-12-19 在合并前补齐）：

- P-1：`App.xaml.cs` 注册 `DispatcherUnhandledException`、`AppDomain.UnhandledException`、`TaskScheduler.UnobservedTaskException`；致命异常按「写日志 → 尽力恢复原生桌面状态 → 释放托盘与单实例锁 → 退出」处理，且不删除 `session.lock`。
- P-2：新增 `ISessionMarkerService` / `FileSessionMarkerService`，启动获取单实例后检测并写入 `cache/session.lock`（JSON：`processId`、`startedAt`），正常退出删除；下次启动检测到残留时记录警告并输出上次会话信息。
- P-3：合并 `feature/m1-foundation` → `main` 并打标签 `m1-base-framework`。
- P-4：新增根目录 `global.json` 锁定 SDK `11.0.101`（`rollForward: latestFeature`）；README 开发环境同步说明。
- P-5：`.screenshots/`、`.workbuddy/` 加入 `.gitignore`。
- I-1：`IAppSettingsRepository` 增加 `SetManyAsync`，`AppSettingsService` 的整体保存与默认值纠正改为单事务批量写入。
- I-2：SQLite 连接明确启用内置连接池（`Pooling = true`），批量写入共享同一连接与事务。
- I-3：`IAppLogger` 补齐 `Trace` / `Debug`，`FileLogger` 实现对应输出；`critical` 日志级别映射到 Error 门槛，避免屏蔽错误日志。
- I-4：`tests/Desktop.Tests` 将在 M2 中填充纯函数单元测试（`GroupHitTester`、`GroupIconGridLayout`、坐标换算）。

自测结果：

- `dotnet build DesktopOrganizer.slnx`：0 错误、0 警告。
- `dotnet test tests/Core.Tests/Core.Tests.csproj`：20 个测试全部通过。
- 运行自测（Windows 11、150% DPI）：
  - 首次启动自动创建 `%AppData%\DesktopOrganizer\` 下目录与文件，写入 `desktop.db`（`user_version = 1`、4 张表、7 个默认配置键）与默认 `config.json`；
  - 主管理窗口显示正常，4 个导航页切换正常、界面无显示异常（已逐页截图检查）；
  - 关闭主窗口后进程存活、窗口隐藏；托盘消息窗口与托盘图标注册成功；
  - 第二次启动时新进程发送激活请求后退出，原进程窗口重新显示（进程数保持 1）；
  - 托盘右键菜单 7 项顺序与文案正确，含分隔线；「锁定桌面布局」勾选状态与 `AppSettings.layoutLocked` 同步；托盘「打开管理中心」可恢复隐藏窗口；托盘「退出软件」进程完全退出；
  - 通过通用设置页「退出软件」退出时保存窗口位置与大小，下次启动按保存的位置 / 大小恢复；
  - 日志正常记录启动、配置加载、托盘注册、窗口隐藏 / 显示、退出等事件。
- 已知说明：M1 托盘图标使用系统默认应用程序图标，待 M5 制作安装包时替换为正式应用图标；「显示 / 隐藏全部桌面组件」菜单项在 M1 为空操作占位，M4 接入组件管理器。

---

### M2 Windows 桌面集成（最高优先级）

**对应原方案**：阶段二 —— 获取 Windows 桌面文件；获取桌面图标和图标位置；实现桌面分组显示层；完成桌面图标拖拽；完成分组归属判断；实现 Explorer 重启恢复；测试多显示器和 DPI。
**验收目标（原方案）**：真正能够在 Windows 桌面上创建分组，并且正常管理真实桌面文件。

> 本里程碑分为「M2.0 技术验证门禁」和「M2.1–M2.7 正式开发」两段。**M2.0 未全部通过前，不得进入正式开发。**

#### M2.0 底层技术验证（POC，门禁）

原方案明确指出：不能直接让 AI 使用 `FindWindow`、`SysListView32` 和 `LVM_*` 消息随意修改桌面图标位置就认为桌面整理完成；且 `IShellFolderView` 已不适用于 Windows 7 及更新版本，应使用 `IShellView`、`IFolderView` 等后续 Shell 接口。

在 `DesktopOrganizer.Desktop/ShellIntegration/` 中编写最小原型（不接入正式 UI、不写业务库），在 **Windows 10 与 Windows 11** 上分别完成以下 5 项验证：

| 编号 | 验证项（原方案） | 通过标准 |
| --- | --- | --- |
| POC-1 | 能否正确获取当前桌面的图标、名称和图标位置 | 能枚举用户桌面与公共桌面中的文件、文件夹、快捷方式，名称与文件系统路径正确，图标坐标与实际显示位置一致；新增 / 删除桌面文件后可刷新得到正确结果 |
| POC-2 | 能否将分组面板显示在桌面图标后方 | 测试面板位于壁纸之上、原生图标之下；普通应用窗口可正常遮挡面板；面板内容区不拦截原生图标点击、双击、右键；不显示任务栏按钮、不抢占焦点；按 `Win+D` 后表现符合预期 |
| POC-3 | 用户拖动图标后，软件能否正确判断其所在分组 | 拖动结束后能读取到图标最新位置；按「图标中心点落入分组内容区」判定归属正确；拖入、拖出、分组之间拖动均可判定；结果可写入数据库 |
| POC-4 | Windows Explorer 重启后能否恢复分组和图标状态 | 结束并重启 `explorer.exe` 后，软件无需重启即可重新获取 Shell 视图，自动恢复分组面板、组内图标位置与归属；恢复过程有重试机制 |
| POC-5 | 多显示器、不同 DPI 缩放以及分辨率变化后是否正常 | 两台显示器不同缩放（如 100% / 150%）下，面板与组内图标位置正确、无偏移；切换主显示器、修改分辨率后面板回到合法区域；坐标换算结果可重复 |

补充验证项（需在 POC 结论中给出明确实现方式，不改变方案 A/B 选择）：

| 编号 | 验证问题 | 产出要求 |
| --- | --- | --- |
| POC-6 | 折叠分组时隐藏组内图标、一键隐藏全部分组时的图标处理方式 | 给出在方案 A 下稳定可行的实现方式及限制，作为 M2/M3 设计输入 |
| POC-7 | 系统虚拟图标（此电脑、回收站、控制面板等）的读取结果与处理边界 | 确认可读取但无真实文件路径，记录为不参与分组 / 自动整理（见 D-3） |

**门禁判定**：

- POC-1 至 POC-5 全部通过 → 记录验证结论（写入 PR 描述或里程碑记录），进入 M2.1。
- 任一项在目标 Windows 版本上无法稳定通过 → **停止开发并上报**，评估是否按原方案切换为方案 B（由软件自己创建桌面显示层），经用户确认后修订本计划；不得使用未经验证的脆弱消息机制绕过。

> **2026-12-19 执行结果**：在当前 Windows 11 26H2（Build 26300，**2026-09-29 正式发布版**）环境执行 M2.0 验证：POC-1 通过、POC-3 通过（含移动与恢复实测）、POC-2 **未通过**（标准 Shell 接口无法把面板绘制在原生图标后方）、POC-6 结论为方案 A 下无法单独隐藏组内图标；POC-4/5 按门禁未继续执行。详见 [M2_POC_RESULTS.md](M2_POC_RESULTS.md)。按门禁已停止 M2.1 及后续正式开发，等待方案决策后修订计划。
>
> **同日补充外部核实**（详见 [M2_POC_RESULTS.md 第 10 节](M2_POC_RESULTS.md#10-外部核实与方案评估2026-12-19-补充)）：POC-2 失败结论获第三方同环境实测印证；版本性质由「预览分支」更正为**正式发布版**；23H2 / 24H2 已停止支持，兼容性复测方案战略价值低；「无法实现图标后半透明背景」确认为 24H2+ 平台约束而非特定方案缺陷。**评估结论为建议采纳方案 A′**（原生图标 + 上方镂空覆盖层）。
>
> **2026-12-19 确认与定向验证**：D-11 **已确认采用方案 A′**；方案 A′ 定向验证全部通过（多镂空面板渲染、内容区命中 `SysListView32`、标题栏 / 边框命中面板、Win+D 可见、Explorer 重启后面板自动重建、生产代码集成移动图标并恢复），详见 [M2_POC_RESULTS.md 第 11 节](M2_POC_RESULTS.md#11-方案-a-定向验证与审批结论核实2026-12-19开发方独立验证)。M2.1–M2.7 按以下方案 A′ 修订执行。

#### M2.1 桌面 Shell 集成层（`DesktopOrganizer.Desktop/ShellIntegration`）

1. 实现 `ShellDesktopIconHost : IDesktopIconHost`：
   - 通过 `IShellWindows` 获取桌面 Shell 视图，依次取得 `IServiceProvider` → `IShellBrowser` → `IShellView` → `IFolderView` / `IFolderView2`，并结合 `IShellFolder` / `IShellItem` 获取项目名称与文件系统路径；
   - 枚举桌面项目并映射为 `DesktopIconInfo`（文件路径、显示名、是否文件夹、是否虚拟图标、所属显示器、坐标、尺寸）；
   - 通过 `IFolderView` / `IFolderView2` 提供的定位接口（如 `SelectAndPositionItems`，具体以 POC-1、POC-3 实测结论为准）移动图标位置；
   - 订阅 Shell 变更通知（如 `SHChangeNotifyRegister`），在桌面文件新增 / 删除 / 重命名 / 移动后触发 `IconsChanged`；
   - 监听 Explorer 重启信号并触发 `ShellRestarted`。
2. 坐标统一在 Shell 集成层内换算为「相对所属显示器左上角的物理像素」，业务层不接触 Shell 原始坐标。
3. 不直接移动、重命名或删除任何文件。

#### M2.2 桌面分组显示层（`DesktopOrganizer.Desktop/DesktopHost`、`DesktopGroups`）

> **【方案 A′ 修订】** 不再追求「面板位于原生图标后方」与半透明背景（Win11 24H2+ 平台约束，见 POC-2 / D-11）；改为 `SHELLDLL_DefView` 上方**镂空覆盖层**。

1. 实现 `WpfDesktopGroupPanelHost : IDesktopGroupPanelHost`（已完成核心）：为每个 `DesktopGroup` 创建 / 更新 / 隐藏 `HwndSource` 子窗口，`ParentWindow = SHELLDLL_DefView`，`WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS`，**禁止 `WS_EX_LAYERED` 与 `UsesPerPixelOpacity`**，用 `SetWindowPos(HWND_TOP)` 置于原生图标上方。
2. 面板结构：不透明标题栏（高 36 DIP，显示分组名称）+ 3 DIP 边框；通过 `SetWindowRgn`（`CreateRoundRectRgn` 外圈圆角矩形 − `CreateRectRgn` 内容区矩形，`RGN_DIFF`）把内容区从窗口区域中完全镂空。内容区不存在面板窗口，由 `SysListView32` 原生处理图标点击 / 双击 / 右键 / 拖拽。
3. 折叠状态（`IsCollapsed`）：窗口高度收缩为标题栏高度（约 36 DIP × DPI 缩放），区域只保留圆角标题条，不镂空；组内图标按 D-9 由 `DesktopLayoutCoordinator` 移回桌面自由区（非隐藏）。
4. 面板几何：按 `MonitorId / X / Y / Width / Height` 定位，显示器相对坐标 + 显示器 `Bounds` 原点换算为 DefView 子窗口坐标；`BackgroundColor` 作为标题栏 / 边框底色（不透明），`Opacity` 字段保留但**在桌面层不表现为半透明**（M3 视觉设计时按 D-2 备注重新确认呈现方式）。
5. 面板宿主每 300 ms 监测 `SHELLDLL_DefView` 句柄变化；Explorer 重启导致旧 DefView / 面板销毁时，销毁旧句柄并在新 DefView 上重建全部分组面板（已实测通过；不反向写 DefView / SysListView32，遵守只读 + 挂载约束）。
6. 分组面板层与管理中心窗口互不影响：管理中心关闭 / 隐藏不影响面板显示。

#### M2.3 桌面图标与分组同步（`DesktopOrganizer.Desktop/DesktopItems`）

1. 实现 `DesktopLayoutCoordinator`，负责「分组数据 ↔ 桌面图标位置」的双向同步，依赖 `IDesktopIconHost`、`IDesktopGroupService`、`IDesktopItemService` 与 `Core.Services` 中的纯规则：
   - **启动时**：加载 `DesktopGroups`、`DesktopItems` → 显示分组面板 → 将已归属图标依次排入对应分组内容区；
   - **拖拽结束**：读取图标最新位置 → 用 `GroupHitTester` 判定所属分组 → 更新数据库归属与 `SortOrder`；
   - **桌面文件新增**：不自动归属，保持未分组状态显示在桌面自由区；
   - **桌面文件删除**：删除对应 `DesktopItems` 记录；
   - **桌面文件重命名**：更新记录中的 `FilePath` 与 `DisplayName`；
   - **Explorer 重启**：按 M2.4 处理。
2. 归属判定规则（详见 [INTERFACES.md 第 6.2 节](INTERFACES.md#62-分组归属判定与排序规则)）：
   - 以图标中心点为判定点，判断是否落在分组内容区矩形内；
   - 仅展开（非折叠）的分组参与判定；
   - 多个分组矩形重叠时，按面板 Z 序从上到下命中第一个；
   - 命中 → 归属该分组；未命中任何分组 → 从分组移除（原文件不受影响）。
3. 组内排序规则：图标进入分组或组内拖动后，按图标最终位置从上到下、从左到右（Y 升序，Y 相同按 X 升序）重新编号 `SortOrder`（从 0 开始连续编号），并写回数据库。
4. 组内排布：使用 `GroupIconGridLayout` 按网格整齐排列组内图标。**POC-3 实测修正**：原生桌面开启 `FWF_SNAPTOGRID`，150% DPI 下实际网格间距为 115×117 物理像素（约 76.7×78 DIP），且 `SelectAndPositionItems` 会把图标吸附到原生网格并钳制在可见桌面内；因此正式排布必须以 `IFolderView.GetSpacing` 与原生网格原点为基准（`GroupGridMetrics` 的 88×96 仅作 DIP 参考基线，M2.3 按 DPI / 原生间距调整），否则图标会被系统重新吸附到非预期位置。

#### M2.4 Explorer 重启与桌面变更恢复

1. 监听 `ShellRestarted`：释放旧的 Shell COM 视图对象，按退避策略重新获取桌面视图（重试直至 Shell 可用，上限与间隔在实现中确定并记录），随后重新枚举桌面、重新挂载全部分组面板、重新应用已保存的分组图标位置。
2. 恢复过程中不修改数据库中的用户分组数据；仅当发现桌面文件已被删除 / 重命名时按 M2.3 规则同步记录。
3. 恢复全过程写入日志；恢复失败时提示用户并保留可重试入口（如重新初始化桌面层）。

#### M2.5 持久化与重启恢复

1. 分组位置、尺寸、折叠 / 锁定状态、图标归属与排序全部通过仓储持久化到 `desktop.db`。
2. 关闭软件后重新启动：分组面板与组内图标恢复到上次保存的状态；未分组图标保持桌面原生位置。
3. 为兼容后续「布局自动保存」，统一通过 `ILayoutService.SaveLayoutAsync()` 在布局变更结束后保存（M2 先保证关键操作即时写库）。

#### M2.6 测试与 M2 验收

单元测试（`tests/Core.Tests` / `tests/Desktop.Tests`）：

- `DesktopItemClassifier` 归类规则（M3 使用，M2 可先建立纯函数）；
- `GroupHitTester`：中心点命中、边界点、重叠分组 Z 序、折叠分组不参与；
- `GroupIconGridLayout`：不同尺寸 / 数量下的网格位置换算与 SortOrder 排序；
- 坐标归一化换算（显示器偏移、不同 DPI）纯逻辑测试。

**M2 验收清单**：

- [x] M2.0 验证已记录结论，方案决策 D-11 已确认采用方案 A′（POC-2 严格定义未通过；A′ 定向验证通过，见 M2_POC_RESULTS 第 11 节）
- [x] 在真实 Windows 桌面上可创建至少 2 个分组面板（方案 A′：不透明标题栏 + 边框镂空覆盖层），内容区不遮挡且不干扰原生图标操作（真实 App 实测，见 M2.3–M2.5 与 M2.6 记录）
- [x] 将真实桌面文件 / 快捷方式图标拖入分组后，图标整齐排列在分组内，数据库记录归属正确（真实 App 拖入测试通过）
- [x] 将图标拖出分组后，归属记录移除，文件仍在原桌面路径（真实 App 拖出测试通过）
- [x] 双击、右键系统菜单、重命名、删除到回收站、打开文件所在位置等原生操作均正常可用（右键菜单与双击已实测；重命名 / 删除 / 打开位置由同一原生 `SysListView32` 菜单提供，菜单项可见）
- [x] 桌面新建 / 删除文件后，软件数据同步正确（不错误归类新文件）（`DesktopLayoutCoordinatorTests` 覆盖 Removed / Renamed；Added 按设计忽略）
- [x] 结束并重启 `explorer.exe` 后，无需重启软件即可自动恢复分组面板与图标位置（真实 App 实测通过）
- [x] 关闭并重新启动软件后，分组与图标归属恢复（真实 App 强杀重启 + `session.lock` 异常恢复实测通过）
- [x] 双显示器不同 DPI 缩放下基础显示与坐标正确（**环境限制项**：当前环境仅单显示器 2560×1600 @150% DPI，未做真机多屏验证；纯坐标换算单元测试已通过；用户 2026-12-19 确认接受该限制并同意合并 M2）
- [x] `tests/Core.Tests`、`tests/Desktop.Tests` 全部通过（Core 33 + Desktop 18 = 51 项）
- [x] `dotnet build DesktopOrganizer.slnx` 0 错误、0 新增警告

#### M2.3–M2.5 实现与验证记录（2026-12-19）

已实现：

- `Core.Services`：`DesktopGroupService`（分组 CRUD / 边界与外观 / 折叠锁定 / 全部可见性标记）、`DesktopItemService`（归属、移出、排序、重命名同步）。
- `Desktop/DesktopItems/DesktopLayoutCoordinator`：启动 / Explorer 重启恢复面板与图标排布；拖拽结束命中判定与归属；组内按位置重排并排布；桌面文件删除 / 重命名同步；空图标快照保护（Shell 重启中间态不误删归属记录）。
- **组内排布修正**：以桌面上现有图标的原生网格位置作为晶格基准，避开被未分组 / 其他分组图标占用的单元格（防止移动图标时顶替已有图标造成连锁误判）；按原生间距（150% DPI 下 115×117）计算列 / 行。
- `ShellDesktopIconHost` 完善：600 ms 低频快照轮询检测拖动结束（Moved）、桌面文件新增 / 删除 / 重命名（同位置配对）、Explorer 重启；自身移动后立即刷新基线避免误报。
- `App.xaml.cs` 组合根接入桌面层：启动时加载分组与归属并显示面板 / 排布展开分组图标；退出与致命异常时释放覆盖层（不触碰原生桌面壳层）。

端到端验证（真实 App，Windows 11 26H2，2560×1600 @150% DPI）：

- 启动恢复：预置 2 个分组（展开「常用软件」+ 折叠「工作文件」），App 启动后正确显示镂空面板，测试文件夹图标按归属排入分组内容区；无连锁误移其他图标。
- 拖拽归入：外部进程移动未分组测试文件夹到分组内容区网格后，App 轮询识别 Moved → 写入 `DesktopItems` 并重排，日志「图标归入分组 常用软件」。
- 拖出分组：将已归入图标移出内容区后，App 移除归属记录，日志「图标移出分组」。
- 异常退出恢复：强杀进程后重启，日志检测 `session.lock` 残留（异常会话），重新加载分组与归属并重排图标成功。
- Explorer 重启：强杀 `explorer.exe` 自动重启后，DefView 变化日志出现，面板宿主自动重建面板、归属记录保留（修复了重启中间态空图标快照误删归属记录的问题）并重新排布图标。
- 测试：`Core.Tests` 33 项 + `Desktop.Tests` 13 项 = **46 项全部通过**；`dotnet build` 0 错误 0 警告。

尚未完成（M2.6 收尾）：

- 多显示器 / 不同 DPI / 分辨率变化实测（当前环境仅单显示器 150% DPI；坐标换算纯逻辑测试已通过）。
- Windows 10 环境兼容性验证（当前环境仅 Win11 26H2）。
- 原生双击 / 右键菜单 / 重命名 / 删除到回收站 / 打开文件位置等人工验收清单逐项勾选（A′ 内容区镂空后由 `SysListView32` 原生处理，命中测试已验证）。
- `ILayoutService` 与 `ShellFileService` 等留待 M3 / M4 按需完善（当前即时写库 + 会话标记已覆盖 M2 持久化与异常恢复）。

#### M2.6 收尾验证记录（2026-12-19，当前环境：Windows 11 26H2 单显示器 150% DPI）

已补充并验证：

- **协调器单元测试**（`tests/Desktop.Tests/DesktopLayoutCoordinatorTests.cs`，5 项）：启动显示面板且只排布展开分组；排布避开未分组图标占用槽位；拖入 / 拖出归属变更并排布；Renamed / Removed 事件同步归属；Shell 不可用空快照不误删记录。`Desktop.Tests` 18 项 + `Core.Tests` 33 项 = **51 项全部通过**。
- **原生交互实测**（真实 App + 分组内测试文件夹）：
  - 图标中心 `WindowFromPoint` 命中 `SysListView32`（原生桌面图标视图），面板内容区不拦截输入；
  - 右键图标弹出 Windows 原生上下文菜单（剪切 / 复制 / 重命名 / 删除 / 打开 / 固定到快速访问 / 属性等完整条目）；
  - 双击图标成功打开对应文件夹资源管理器窗口。
- **空闲资源基线**（600 ms 快照轮询 + 面板 300 ms 句柄监测，无操作 5 秒采样）：单核 CPU 约 **4.06%**，工作集约 **129.2 MB**。已超过 M5.4「空闲 CPU 平均 ≤ 1%」目标，列入 M5 优化项（候选：改用 `SHChangeNotifyRegister` 等 Shell 通知替代轮询、复用 Shell COM 会话减少枚举开销、降低轮询频率）。
- **空闲资源优化（M3 开工前，2026-12-19，`feature/m3-desktop-management`）**：复用桌面 Shell COM 会话；`DesktopShellSession` 按 PIDL 内容缓存图标元数据（常态轮询每图标仅 `Item` + `GetItemPosition` 两次跨进程调用，仅变化项调用 `IShellItem` 解析）；轮询间隔 600 → 1200 ms、DefView 监测 300 → 1000 ms。25 秒长窗口稳态采样：单核 CPU 约 **0.56%–0.62%**（工作集约 126–128 MB），达到 D-10「空闲 CPU 平均 ≤ 1%」目标。
- **环境限制未验证项**：
  - 双显示器 / 不同 DPI 组合 / 分辨率变化（当前仅单显示器 150% DPI；`DesktopCoordinateConverter` / `MonitorService` 逻辑与单元测试已覆盖，真实多屏行为待目标机器验证）；
  - Windows 10 兼容性（当前仅 Windows 11 26H2）。
  - **处理结果（2026-12-19）**：用户确认接受当前环境限制；M2 已合并 `main` 并打标签 `m2-desktop-integration`。多显示器 / Windows 10 真机兼容性作为未验证环境限制项保留，进入 M5 兼容性测试阶段时继续验证。
- 测试用文件夹、临时分组数据库、临时脚本与进程均已清理。

---

### M3 桌面管理功能

**对应原方案**：阶段三 —— 分组创建、删除、修改名称；分组大小和位置调整；图标拖拽归类；图标排序；自动分类；透明度和颜色设置；一键隐藏和显示。
**验收目标（原方案）**：能够完成日常桌面整理工作。

#### M3.1 默认分组与分组生命周期

1. 首次启动时内置 4 个默认分组（允许用户改名、删除）：**常用软件**、**工作文件**、**文件夹**、**临时文件**；在主显示器右侧按顺序初始化排布，`SortOrder` 依次为 0~3。
2. 实现 `DesktopGroupService` 及管理入口：
   - 创建分组：名称校验规则 —— 去除首尾空白、不能为空、最长 30 个字符、不允许与现有分组重名（不区分大小写，【设计决策】见 D-8，**已确认**：服务层用 `StringComparer.OrdinalIgnoreCase` 校验，不加 DB 唯一约束；`CreateGroupAsync` / `RenameGroupAsync` 当前均未实现查重，M3.1 需补齐）；
   - 修改分组名称；
   - 删除分组：二次确认；删除后组内图标恢复为未分组状态（由外键级联删除 `DesktopItems` 记录，图标回到桌面自由区，原文件不受影响）；
   - 分组列表在管理中心的「桌面整理」页展示，并同步反映到桌面面板。
3. 分组的创建 / 改名 / 删除入口同时支持管理中心与桌面分组标题栏右键菜单（桌面标题栏菜单包含：重命名、折叠 / 展开、锁定 / 解锁、删除）。

#### M3.2 分组位置与尺寸调整

1. 展开 / 折叠状态下均可拖动标题栏移动分组；拖动跨显示器时，松开后按新所属显示器换算并保存 `MonitorId` 与相对坐标。
2. 支持拖动边缘调整分组宽高；最小尺寸限制为「不小于 1 个图标单元格宽 + 内边距」与「不小于标题栏高 + 1 行图标单元格高 + 内边距」。
3. 尺寸变化后重新计算组内图标网格位置并应用。
4. `IsLocked = true` 时禁止拖动标题栏与调整尺寸（锁定用于避免误操作），但允许通过标题栏按钮折叠 / 展开；锁定状态持久化并在界面显示反馈。
5. 拖动 / 缩放结束后立即写入数据库并重新排布组内图标。

#### M3.3 图标拖拽归类、排序、折叠与锁定

1. 拖拽归类：沿用 M2 的归属判定与同步逻辑，补齐 M3 的交互细节（拖动过程中不频繁读写库，仅在拖动结束触发同步）。
2. 组内排序：在组内拖动图标调整顺序，按最终位置重新计算 `SortOrder` 并保存；重启 / Explorer 重启后保持顺序。
3. 折叠与展开（按 D-9 / D-11）：折叠时面板仅保留标题栏、组内图标按 D-9 **移回桌面自由区**（非隐藏，归属记录保留），状态写入 `IsCollapsed`；自由区落点排除已占用槽位与分组面板区域（冲突时优先保留用户位置）；折叠期间用户手动移动图标以用户最后位置为准（不自动拉回，拖入其他展开分组则改归该组，停留在自由区则移出分组）；展开时恢复面板尺寸并按归属与 `SortOrder` 将仍在组内的图标移回分组内容区。
4. 锁定：分组位置锁定状态写入 `IsLocked`。

> **M3.2 / M3.3 实现记录（2026-12-19，`feature/m3-desktop-management`）**：
> - M3.2：`WpfDesktopGroupPanelHost` 处理标题栏拖动（`WM_LBUTTONDOWN` / `WM_MOUSEMOVE` / `WM_LBUTTONUP`）与左 / 右 / 下边缘缩放（最小尺寸按 `GroupGridMetrics × DPI`），`IsLocked` 时忽略拖动与缩放；松开后通过 `BoundsChanged` 事件交由 `DesktopLayoutCoordinator` 调用 `UpdatePlacementAsync` 保存（含跨显示器 `MonitorId` 换算与工作区钳制）并重新排布展开分组图标；标题栏与边缘悬停切换光标。
> - M3.3：折叠 / 展开按 D-9 实现（`DesktopFreeSlotFinder` 计算自由区空槽，排除所有图标（含系统虚拟图标）占用槽位与分组面板区域）；展开按归属与 `SortOrder` 排回内容区；折叠期间用户移动图标沿用 M2 归属判定（以用户最后位置为准、移出分组或改归其他展开分组）。`ShellDesktopIconHost` 增加自身移动目标位置记录（`PendingSelfMove`），抑制 Shell 位置更新滞后导致的自身移动误报为「用户拖动」；组内按位置排序重算 `SortOrder` 的逻辑已由测试覆盖。
> - 测试：`DesktopFreeSlotFinder` 3 项 + 协调器 4 项（位置尺寸保存重排、折叠释放 / 展开收回、折叠期间用户移动、组内排序）+ 服务 `UpdatePlacementAsync` 1 项；全部 67 项测试通过，构建 0 错误 0 警告；真实环境已验证拖动、缩放、锁定禁止拖动、折叠释放 / 展开收回。

#### M3.4 透明度、颜色与外观设置

1. 分组属性：`BackgroundColor`（`#RRGGBB`）与 `Opacity`（0.0–1.0）。**方案 A′ 约束**：桌面层无法呈现真正的半透明背景（见 M2_POC_RESULTS 第 10.3 节），`BackgroundColor` 用于不透明标题栏 / 边框。
2. **`Opacity` 语义已确认（D-11，2026-12-19）：V1 不在分组外观中提供透明度控件**，字段保留但不暴露给用户。`DesktopGroup.Opacity`、DDL 列与 `DesktopGroupPanel.Opacity` 全部保留（将来若找到可行方案或切换方案 B 无需数据迁移），但 `WpfDesktopGroupPanelHost` 当前本就未使用该字段，V1 不得在 UI 上提供无效滑块，也不得伪称已实现桌面半透明。
3. 管理中心的「外观设置」页提供：全局主题、分组标题栏 / 边框颜色设置。**不提供分组透明度控件**；小组件背景透明度在 M4 由 `WidgetHost` 实现（独立顶层窗口，不受 `WS_EX_LAYERED` 限制），V1「透明度设置」功能由小组件承载。
4. 主题选项（【设计决策】D-2，默认「深色」）：深色 / 浅色 / 跟随系统；主题影响管理中心窗口与分组面板的默认配色、小组件默认文字颜色等外观，不改变分组数据。
5. 默认外观初版基线：分组背景色深色主题 `#1F2A37`、浅色主题 `#FFFFFF`；字体与对比度保证在常见壁纸上清晰可读。面板圆角、间距等在实现时按「简洁、技术感、层次分明」的原则确定并自测。

#### M3.5 一键隐藏和显示（全部分组）

1. 在管理中心「桌面整理」页提供「隐藏全部分组 / 显示全部分组」按钮（托盘菜单的显示 / 隐藏项只针对桌面组件，见原方案托盘设计）。
2. 行为约定（【设计决策】）：
   - 隐藏全部分组：隐藏所有分组面板与组内图标，组内图标临时回到未分组桌面状态（图标移回桌面自由区显示）；**数据库中的归属关系保留**；`AppSettings.groupsVisible = false`。
   - 显示全部分组：重新显示分组面板，按数据库归属重新将图标排入分组；`AppSettings.groupsVisible = true`。
   - 应用重启后按 `groupsVisible` 恢复隐藏 / 显示状态。

#### M3.6 桌面自动整理（自动分类）

1. 实现 `DesktopItemClassifier`（`Core.Services`），分类规则**严格按原方案**：

   | 分类 | 识别规则（扩展名不区分大小写） |
   | --- | --- |
   | 应用程序 | `.exe`、`.lnk` 等快捷方式 |
   | 图片 | `.jpg`、`.png`、`.bmp`、`.webp`（`.jpeg` 与 `.jpg` 同族，一并归入图片） |
   | 文档 | `.docx`、`.xlsx`、`.pdf`、`.txt` |
   | 视频 | `.mp4`、`.avi`、`.mov` |
   | 文件夹 | 文件夹对象（优先于扩展名判断） |
   | 其他 | 无法归入以上类别的项目 |

2. 处理所有未分组的桌面项目（含回收站 / 此电脑 / 控制面板等系统虚拟图标；2026-12-21 按用户要求修订 D-3：虚拟图标以 `DesktopIconInfo.Key = shell:<PIDL 十六进制>` 作为归属标识参与分类、拖入分组与随分组移动）。
3. `AutoOrganizeService` 提供两段式流程：
   - `PreviewAsync()`：扫描当前**未分组**的桌面项目 → 按规则分类 → 生成预览数据（分类、计划归入的目标分组名称、项目清单）；
   - `ApplyAsync(preview)`：仅在用户确认后执行 —— 按分类创建 / 复用同名分组（目标分组不存在时自动创建，【设计决策】D-1），将对应图标归入分组并排布。
4. 预览窗口（`AutoOrganizePreviewDialog`）展示每个分类下的项目列表、数量与目标分组；用户可取消，取消时不产生任何改动；执行后仅更新归属记录与图标显示位置，不移动源文件。
5. 重复执行是幂等的：已归入分组的不再出现在预览中。

#### M3.7 桌面图标管理与原生能力验证

在方案 A 下，原方案的桌面图标操作由 Windows 原生桌面直接提供，本任务聚焦「验证分组层不破坏这些原生能力」并补齐数据同步：

1. 验证并确保可用：双击打开文件 / 文件夹 / 快捷方式；右键打开系统菜单；重命名；删除（进入回收站）；打开文件所在位置；拖入 / 拖出分组；自动检测桌面新增 / 删除文件。
2. 同步规则（与 M2.3 一致）：重命名更新 `FilePath` 与 `DisplayName`；删除移除记录；新增不自动归属。
3. 实现 `ShellFileService : IShellFileService`（Shell COM / Shell API 封装），为管理界面及未来方案 B 提供文件打开、定位、重命名、删除到回收站能力；V1 不在分组界面新增额外工具栏，原生右键菜单即为主要入口。
4. 若发现分组面板遮挡导致某项原生操作失效，必须修复面板的点击穿透 / 层级实现，不得以自绘菜单替代原生能力。

#### M3.8 管理中心的「桌面整理」与「外观设置」页面

1. **桌面整理页**：
   - 分组列表：显示每个分组的名称、图标数量、锁定 / 折叠状态、可见状态；
   - 操作：新建分组、重命名、删除、锁定 / 解锁、折叠 / 展开；
   - 「自动整理」按钮：打开分类预览窗口；
   - 「隐藏全部分组 / 显示全部分组」按钮。
2. **外观设置页**：
   - 主题选择（深色 / 浅色 / 跟随系统）；
   - 分组标题栏 / 边框颜色设置（即时预览并保存；按 D-11 **不提供分组透明度控件**）；
   - 控件风格简洁、清晰、无复杂动画。

#### M3.9 测试与 M3 验收

单元测试（`tests/Core.Tests`）：

- `DesktopItemClassifier`：大小写扩展名、文件夹优先、`jpeg` 归图片、未知扩展名归其他、虚拟项不参与；
- `AutoOrganizeService` 预览与执行逻辑（使用内存仓储或临时 SQLite）；
- 分组名称校验规则；
- 隐藏 / 显示状态切换后归属数据保持不变。

**M3 验收清单**：

- [x] 首次启动生成 4 个默认分组且可改名、删除（`DefaultGroupInitializer`；改名 / 删除经服务与协调器测试覆盖）
- [x] 分组可创建、改名、删除；删除后组内图标回到未分组状态，原文件仍在桌面（SQLite 外键级联 + `DesktopGroupServiceTests` / 协调器测试）
- [x] 分组可拖动位置、调整宽高；锁定时不可移动 / 缩放（单显示器真机自验拖动 / 右边缘缩放 / 锁定禁止拖动；跨显示器坐标换算由 `DesktopCoordinateConverter` 单测覆盖，真机多屏留待 M5 环境限制项）
- [x] 图标可拖入 / 拖出 / 分组间移动；组内拖动排序在重启后保持（M2 真机拖拽验证 + M3 按位置重排 `SortOrder` 协调器测试 + 启动按 `SortOrder` 排布）
- [x] 分组可折叠 / 展开，折叠状态重启后保持（真机自验折叠释放 / 展开收回；`IsCollapsed` 持久化；D-9）
- [x] 分组背景颜色可调并即时生效、重启后保留（外观设置页色块即时保存并刷新面板；透明度控件按 D-11 不提供，透明度由 M4 小组件承载）
- [x] 自动整理预览准确展示 6 类项目，取消无副作用，确认后仅修改归属、不移动文件（预览窗口真机自验并验证取消无副作用；确认执行由 `AutoOrganizeServiceTests` 覆盖；为避免移动真实桌面 60+ 图标，未在真机对全部真实桌面项目执行确认）
- [x] 双击、右键菜单、重命名、删除到回收站、打开文件所在位置均正常（方案 A′ 内容区由原生桌面处理，M2.6 已验证双击 / 右键；`ShellFileService` 的打开、定位、重命名、删除到回收站已实现并由 `ShellFileServiceTests` 覆盖重命名与回收站删除）
- [x] 「隐藏全部分组 / 显示全部分组」行为正确，重启后保持（真机自验隐藏 / 重启保持隐藏 / 显示恢复与 `groupsVisible` 持久化；协调器测试覆盖归属保留与图标自由区释放）
- [x] 管理中心「桌面整理」「外观设置」两页功能可用、界面无显示异常（真机截图自验：桌面整理页分组列表 / 新建 / 自动整理 / 隐藏显示按钮；外观设置页主题切换浅色生效并保存、分组颜色即时保存）
- [x] `tests/Core.Tests` 全部通过；`dotnet build DesktopOrganizer.slnx` 0 错误、0 新增警告

#### M3.4 – M3.9 实现记录（2026-12-19）

- **M3.4 主题与颜色**：新增 `AppThemeManager`（App/Services）解析深色 / 浅色 / 跟随系统（读取 `AppsUseLightTheme`）并替换应用资源画刷；`Theme.xaml` 与各 View 画刷引用改为 `DynamicResource` 支持运行时切换；「外观设置」页提供主题三选项与按分组色块（16 色预设）即时保存 `BackgroundColor`，不提供分组透明度控件（D-11）；`WpfDesktopGroupPanelHost` 边框色随主题（深色 `#4EA1FF` / 浅色 `#2563EB`）并在主题变化时重建面板；协调器新增 `SetAppearanceAsync` 保留 `Opacity` 字段不变。
- **M3.5 隐藏 / 显示全部分组**：「桌面整理」页按钮；协调器新增 `SetAllGroupsVisibleAsync`（隐藏时释放组内图标到自由区并保留归属、隐藏全部面板、写 `groupsVisible=false`；显示时重建面板并按归属排布）；`ReloadAndApplyAsync` 读取 `groupsVisible`，重启 / Explorer 重建时保持隐藏不排布。
- **M3.6 自动整理**：`DesktopItemClassifier` 按 6.1 规则分类；`AutoOrganizeService` 实现 `PreviewAsync` / `ApplyAsync`（排除已分组项、复用或新建同名分组、幂等；2026-12-21 起包含回收站等虚拟图标，以 `shell:<PIDL>` 为归属标识）；「自动整理」按钮弹出 `AutoOrganizePreviewDialog` 展示分类 / 数量 / 目标分组（新建或复用）；确认后执行并调用协调器强制刷新；取消无副作用。
- **M3.7 Shell 文件操作**：`ShellFileService` 实现打开、`explorer /select` 定位、重命名（校验非法 / 重名）、`SHFileOperationW` + `FOF_ALLOWUNDO` 删除到回收站（禁止永久删除）；单元测试覆盖重命名 / 参数校验 / 回收站删除。
- **M3.8 管理页面**：桌面整理页（分组列表含可见 / 折叠 / 锁定状态 + 操作 + 新建 / 自动整理 / 隐藏显示）；外观设置页（主题 + 分组标题栏颜色 + 说明）。
- **M3.9 测试与验收**：新增 `DesktopItemClassifier` / `AutoOrganizeService` / `AutoOrganizePreviewDialog`、`DesktopFreeSlotFinder`、协调器（位置尺寸、折叠释放 / 展开、折叠期间用户移动、组内排序、可见性、外观颜色）、`DefaultGroupInitializer`、`UpdatePlacementAsync`、`ShellFileService` 等测试；累计 `Core.Tests` 55 + `Desktop.Tests` 32 = **87 项全部通过**，`dotnet build` 0 错误 0 警告。
- **真机自验摘要**（临时测试文件已清理）：桌面整理页与外观设置页渲染正常；浅色主题切换即时生效并持久化；分组色块即时保存并更新面板；「自动整理」预览展示分类与目标分组、取消后数据库无变化；「隐藏全部分组」面板全部隐藏、重启保持隐藏、再「显示全部分组」恢复；拖动 / 缩放 / 锁定禁止拖动 / 折叠释放 / 展开收回已在 M3.2–M3.3 真机自验。系统虚拟图标占用槽位与自身移动误报问题已在 M3.3 修复。

**M3 评审缺陷修复记录（2026-12-19，`fix/m3-review-defects`）**：依据 [M3_REVIEW.md](M3_REVIEW.md) 逐项核实并修复：M3-1 隐藏全部分组时 `HandleMovedIconCoreAsync` 直接返回且 `ArrangeGroupIconsCoreAsync` 增加 `_groupsVisible` 守卫；M3-2 协调器新增 `RefreshGroupsAfterExternalChangeAsync` 仅刷新自动整理受影响分组的面板与排布（不再全量重载，避免无关分组图标跳动），接口注释同步；M3-3 新增 `DefaultGroupInitializer.FindNonOverlappingBounds` 规避已有分组重叠，新建分组与自动整理创建分组均已使用。补充 4 项测试：`Core.Tests` 57 + `Desktop.Tests` 34 = **91 项全部通过**，构建 0 错误 0 警告。观察项 4.2（自动整理多行写入事务）保留后续处理。

---

### M4 小组件功能

**对应原方案**：阶段四 —— 数字时钟、模拟时钟、桌面日历、组件管理中心、组件位置、尺寸及透明度设置、保存和恢复组件布局。
**验收目标（原方案）**：时钟和日历可以独立运行，并且可以自由摆放在桌面上。

#### M4.1 小组件宿主与生命周期

1. 实现 `IDesktopWidget` 统一接口（方法签名与原方案一致，见 [INTERFACES.md 第 5.1 节](INTERFACES.md#51-小组件接口)），所有组件必须通过 `Initialize → Show / Hide → SaveSettings → Dispose` 生命周期管理。
2. 实现 `WidgetHost`：为每个 `WidgetInstance` 创建无边框、透明背景、不显示在任务栏、不出现在 `Alt+Tab` 的小组件窗口，并将其固定在桌面显示层（位于桌面之上、普通应用窗口之下，不抢占焦点、不影响普通窗口使用）。
3. 实现 `WidgetManager`：从 `Widgets` 表加载组件并创建对应 `IDesktopWidget`；负责添加、删除、显示 / 隐藏、锁定、布局保存与恢复。
4. 支持同一类型添加多个组件实例（每个实例有独立 `Id` 与配置）。

#### M4.2 数字时钟组件（`Widgets/Clock`）

1. 显示当前时间、日期、星期（日期与星期可分别隐藏），时间直接读取 Windows 系统时间，不联网。
2. 支持 12 / 24 小时制切换。
3. 支持字体大小、字体颜色、背景透明度设置。
4. 刷新策略：使用对齐到整秒的 1 秒定时器，每秒只更新一次文本；不使用逐帧动画；隐藏时停止定时器。

#### M4.3 模拟时钟组件（`Widgets/Clock`）

1. 传统表盘风格：时针、分针、秒针、刻度；支持尺寸调整；可显示日期、星期（通过设置开关）。
2. 支持字体颜色（表盘刻度与文字配色）、背景透明度设置；`use24Hour` 仅对数字时钟生效，模拟表盘固定 12 小时制。
3. 刷新策略：每秒更新一次指针角度（或更低的必要频率），不逐帧刷新；隐藏时停止定时器。

#### M4.4 桌面日历组件（`Widgets/Calendar`）

1. 显示当前年月与当月日期网格；当前日期高亮显示。
2. 支持上个月 / 下个月切换；点击日期可选中并高亮显示选中日期。
3. 支持星期起始日设置：周日或周一。
4. 仅在月份变化、选中日期变化、跨零点日期变化时重新生成网格并绘制，不每秒重绘；隐藏时停止无关定时器。
5. 第一版只做基础日历，不接入 Google Calendar / Outlook，不做日程同步。

#### M4.5 统一组件管理

1. 管理中心「小组件」页：
   - 添加组件：选择数字时钟 / 模拟时钟 / 桌面日历；
   - 组件列表：显示类型、可见状态、锁定状态；
   - 每个组件的设置编辑：12/24 小时制、显示日期、显示星期、字体大小、字体颜色、背景透明度、星期起始日（按组件类型显示对应项）；
   - 操作：显示 / 隐藏、锁定 / 解锁、删除。
2. 桌面直接操作：组件可在桌面自由拖动、通过边缘调整尺寸；位置（`MonitorId / X / Y / Width / Height`）与尺寸自动保存；锁定时禁止拖动与调整尺寸。
3. 组件配置以 JSON 存入 `Widgets.SettingsJson`（字段与默认值见 [INTERFACES.md 第 6.4 节](INTERFACES.md#64-小组件-settingsjson-契约)）；配置缺失或损坏时回退默认值并记录日志。
4. 组件显示 / 隐藏状态存入 `IsVisible`；关闭软件或重启 Windows 后恢复每个组件的位置、尺寸与样式。

#### M4.6 托盘与全局布局联动

1. 托盘「显示全部桌面组件」：所有组件 `IsVisible = true` 并显示；写入 `AppSettings.widgetsVisible = true`。
2. 托盘「隐藏全部桌面组件」：所有组件隐藏（停止定时器）；写入 `widgetsVisible = false`。
3. 托盘「锁定桌面布局」：全局 `layoutLocked` 开关，锁定所有分组面板（位置 / 尺寸）与所有小组件（位置 / 尺寸）；托盘菜单项显示勾选状态，切换后立即生效并持久化。单个分组的 `IsLocked` 与单个组件的 `IsLocked` 独立于全局锁定，全局锁定开启时等效全部锁定。
4. 应用重启后恢复全局 `widgetsVisible` 与 `layoutLocked` 状态。

#### M4.7 性能

1. 隐藏的组件不保留刷新定时器；窗口不可见时暂停绘制。
2. 全局共享或按组件独立的 1 秒定时器均应避免重复刷新（同一秒内不重复更新界面）。
3. 记录并验证空闲状态下 CPU 占用情况，为 M5.4 优化提供基线。

#### M4.8 测试与 M4 验收

单元测试（`tests/Widgets.Tests`）：

- 日历网格生成：周一 / 周日起始、闰年 2 月、跨年切换、选中日期高亮状态；
- 时钟文本格式化：12 / 24 小时制、日期与星期显示开关；
- 各组件 `SettingsJson` 的序列化、缺失字段默认值、损坏 JSON 回退。

**M4 验收清单**：

- [x] 可从管理中心添加数字时钟、模拟时钟、桌面日历，并同时存在多个实例（真机添加数字时钟 ×2、模拟时钟、桌面日历共 4 实例，垂直堆叠无重叠）
- [x] 数字时钟正确显示时间、日期、星期，12/24 小时制切换生效（真机显示 24 小时制；设置编辑切换为 12 小时制后显示 3:46:50 等并写库）
- [x] 模拟时钟表盘正常、尺寸可调整（真机显示表盘刻度 / 三针；尺寸调整复用同一 `WidgetWindow` 缩放路径，数字时钟边缘缩放 480→660 已验证）
- [x] 日历月视图正确，当前日期高亮，上 / 下月切换正确，点击选中日期有效，星期起始日切换生效（真机月视图与当天高亮验证；周一起始 / 周日起始、闰年、跨年切换、今天 / 选中高亮由 `CalendarGridBuilderTests` 覆盖）
- [x] 组件可自由拖动、调整尺寸、设置背景透明度与字体大小 / 颜色，界面无显示异常（真机拖动 (48,48)→(648,408)、右边缘缩放 480×180→660×180；设置字号 48→36、颜色 #FFFFFF→#FFD166、透明度 0.35→0.85 后即时生效）
- [x] 组件锁定后不可拖动 / 缩放；托盘「锁定桌面布局」同时锁定分组与组件（单个组件锁定后拖动无效；数据库预置 `layoutLocked=true` 模拟全局锁定并重启后，拖动小组件 / 日历 / 分组面板均被禁止；托盘菜单实时点击未自动化走查，处理路径与已验证的 `SetGlobalLayoutLocked` / `ApplyGlobalLayoutLock` 相同）
- [x] 托盘「显示 / 隐藏全部桌面组件」立即生效，重启后保持（托盘菜单已接入 `ShowAllAsync` / `HideAllAsync` 并写 `widgetsVisible`；单独隐藏 / 显示与重启后隐藏状态保持真机验证，托盘菜单点击未自动化走查）
- [x] 关闭并重新启动软件后，组件位置、尺寸、样式、显示状态全部恢复（强制结束后重启：日志「已恢复 4 个桌面小组件」，位置 / 尺寸 / 颜色 / 字号 / 12 小时制 / 锁定状态 / 模拟时钟隐藏状态全部保留）
- [x] 隐藏组件后无无效定时器消耗；空闲占用正常（2 个数字时钟 + 日历可见、模拟时钟隐藏，10 秒采样 0.62%–2.65% 单核，工作集 163–166 MB，较无组件基线 126–128 MB 增长约 37 MB，记录为 M5.4 优化基线）
- [x] `tests/Widgets.Tests` 全部通过；`dotnet build DesktopOrganizer.slnx` 0 错误、0 新增警告

> **M4.1–M4.8 实现记录（2026-12-19，分支 `feature/m4-widgets`，已完成真机验收走查）**
>
> - **M4.1 宿主与管理**：`Widgets/Hosting/WidgetWindow`（无边框、`AllowsTransparency`、`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`、`WM_WINDOWPOSCHANGING` 保持 z 序底部、拖动与八向边缘缩放、锁定禁止）；`WidgetHost` 负责 `WidgetInstance` 相对物理像素 ↔ WPF DIP 换算与拖动 / 缩放后回写；`WidgetManager` 实现 `IWidgetManager` 并扩展 `UpdateSettingsAsync`、`SetGlobalLayoutLocked`、`WidgetsChanged`，负责添加（从上到下堆叠避开已有组件）、删除、显隐、锁定、布局保存恢复；`DigitalClockWidgetFactory` / `AnalogClockWidgetFactory` / `CalendarWidgetFactory` 支持同类型多实例。
> - **M4.2 数字时钟**：时间 / 日期 / 星期（可分别隐藏）、12/24 小时制、字号 / 字体颜色 / 背景透明度；对齐到整秒的 1 秒 `DispatcherTimer`，隐藏时停止，同一秒不重复刷新。
> - **M4.3 模拟时钟**：`AnalogClockFace` 自定义 `OnRender` 绘制表盘、60 刻度、时针 / 分针 / 秒针与可选日期 / 星期；`ClockFormatter.GetAnalogAngles` 纯函数；每秒更新一次，隐藏停止定时器。
> - **M4.4 桌面日历**：`CalendarGridBuilder` 纯函数生成 6×7 月视图（周日起始 / 周一起始、闰年、跨年上下月切换、今天与选中高亮）；`CalendarWidget` 仅在月份 / 选中日期 / 跨零点（零点定时器）变化时重建网格；隐藏时停止零点定时器。
> - **M4.5 统一管理**：管理中心「小组件」页支持添加三类组件、组件列表（类型 / 显隐 / 锁定 / 位置尺寸）、逐项设置编辑（24 小时制、显示日期、显示星期、星期起始日、字体大小 / 颜色、背景透明度）与显示 / 隐藏、锁定 / 解锁、删除；`WidgetSettingsCodec` 按 6.4 契约序列化 / 容错解析（缺失默认、非法值回退并记录日志、JSON 损坏整体回退）。
> - **M4.6 托盘与全局锁定**：托盘「显示 / 隐藏全部桌面组件」接入 `WidgetManager.ShowAllAsync / HideAllAsync`（写 `widgetsVisible`）；「锁定桌面布局」接通 `layoutLocked`，同时作用于分组面板（`WpfDesktopGroupPanelHost.ApplyGlobalLayoutLock`）与全部小组件（`WidgetManager.SetGlobalLayoutLocked`），启动时恢复全局状态。
> - **M4.7 性能**：数字 / 模拟时钟采用对齐整秒的 1 秒定时器，日历采用零点定时器；隐藏组件调用 `Hide()` 停止定时器且窗口不可见时暂停绘制；空闲基线：2 个数字时钟 + 1 个日历可见、1 个模拟时钟隐藏时 10 秒采样单核 0.62%–2.65%、工作集 163–166 MB（M5.4 优化基线）。
> - **M4.8 测试与验证**：`tests/Widgets.Tests` 新增 12 项测试（日历网格生成：周一 / 周日起始、闰年 2 月、跨年切换、今天 / 选中高亮；时钟格式化：12/24 小时制、日期 / 星期开关、指针角度；SettingsJson 序列化、缺失默认、非法值回退、损坏 JSON 回退）；全量测试 `Widgets.Tests` 12 + `Core.Tests` 57 + `Desktop.Tests` 34 = **103 项全部通过**，构建 0 错误 0 警告。
> - **真机验收走查（2026-12-19，临时数据已清理）**：小组件页显示正常；添加 4 个实例（数字时钟 ×2、模拟时钟、桌面日历）后桌面按 48px 间距纵向堆叠显示（半透明圆角卡片、表盘刻度 / 指针、月视图 2026 年 12 月与 19 日高亮）；数字时钟拖动 (48,48)→(648,408)、右边缘缩放 480×180→660×180；设置编辑字号 48→36、颜色 #FFFFFF→#FFD166、背景透明度 0.35→0.85、24→12 小时制后即时生效并写库；单独隐藏 / 显示（`IsVisible` 0↔1）；锁定后拖动无效；强制结束并重启后恢复 4 个组件（隐藏的模拟时钟不显示，位置 / 尺寸 / 样式 / 锁定状态保持）；数据库预置 `layoutLocked=true`（模拟托盘全局锁定）重启后拖动数字时钟、日历与分组面板标题栏均被禁止。托盘菜单鼠标点击与日历上 / 下月按钮点击未自动化走查（其处理逻辑分别由 `ShowAllAsync/HideAllAsync/SetGlobalLayoutLocked` 与 `CalendarGridBuilderTests` 覆盖）。

---

### M5 完善和发布

**对应原方案**：阶段五 —— 开机启动；多显示器适配；软件异常退出恢复；低资源占用优化；Windows 10/11 兼容性测试；软件安装包制作；卸载清理。
**验收目标（原方案）**：可以作为正常的 Windows 桌面软件长期使用。

#### M5.1 开机启动

1. 实现 `RegistryAutoStartService : IAutoStartService`：读写当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `DesktopOrganizer` 项（无需管理员权限）。
2. 通用设置页提供「开机启动」开关，切换时同步注册表与 `AppSettings.autoStart`，并以注册表实际状态为准回显。
3. 卸载时清除该启动项。

> **M5.2–M5.7 开发记录（2026-12-19，`feature/m5-release`）**
>
> - **M5.2 多显示器适配**：`MonitorService` 创建隐藏顶层监听窗口，接收 `WM_DISPLAYCHANGE` / `WM_DPICHANGED` / `WM_SETTINGCHANGE`（WorkArea / WindowMetrics / Display）广播，经 600ms 去抖后触发 `MonitorsChanged`；`DesktopLayoutCoordinator` 与 `WidgetManager` 订阅该事件：原显示器恢复时优先还原曾迁移的分组 / 组件原位置，所属显示器缺失时迁移回主显示器工作区并记住原位置（不丢失数据），分辨率 / DPI / 工作区变化后按新工作区钳制并保存；协调器测试新增「副屏断开迁移并恢复还原」「工作区缩小越界钳制」2 项。坐标基准仍为「相对所属显示器左上角的物理像素」。
> - **M5.3 异常退出与恢复**：M1 已实现的 `session.lock`、全局异常捕获与 `TryRestoreNativeDesktopState`（释放协调器 / 面板宿主 / 图标宿主 / 组件管理器并隐藏主窗口）沿用；真机强制结束进程后校验 `session.lock` 残留、重启日志出现「检测到上次会话异常退出，将执行恢复对账」、桌面分组层重建、已保存的 2 个小组件恢复。
> - **M5.4 低资源占用优化**：数字时钟日期 / 星期行仅在内容变化时更新（避免每秒无意义布局）；时钟定时器对齐整秒且隐藏时停止、日历仅零点定时器触发；数据库写入保持在拖动 / 缩放结束与设置变更时；日志按天滚动与保留天数清理沿用。基线（15 秒采样）：无组件 0.31%–0.42% 单核、工作集 129–131 MB；1 数字时钟 + 1 日历可见 0.52%–1.25% 单核、工作集 175–180 MB。空载平均满足 D-10「空闲 CPU 平均 ≤ 1%」目标。轮询取舍：桌面图标快照 1200ms + DefView 1000ms 为响应速度与空闲 CPU 的折中（已在评审观察项记录）。
> - **M5.5 兼容性记录**：当前环境 Windows 11 26H2（Build 26300.10253）x64、单显示器 2560×1600 @150% DPI，M1–M5.4 全部真机功能验证通过；Windows 10、多显示器不同 DPI、100%/125%/200% 缩放、切换主显示器、分辨率变化、锁屏 / 睡眠唤醒、UAC 弹窗、常见壁纸软件共存等项因环境受限未实测，作为已知未验证项留给发布前人工补测（M2 起用户已确认接受该环境限制）。**2026-12-21 用户完成 Windows 10 x64 虚拟机（125% 缩放）首轮实测**：安装、启动、开机自动启动、卸载均正常；点击「自动整理」后发现部分图标未移入分类框——根因是高 DPI 下原生图标单元格为 93×127 物理像素，默认 320×360 DIP 面板内容区只能排下 3×2=6 个图标，9 个应用图标中排序靠后的 3 个被跳过（`ArrangeGroupIconsCoreAsync` 仅记录「内容区可用网格不足」告警）。已新增 `GroupAutoFitLayout` 自动扩展布局并在协调器排布时接入（内容区不足时按需扩展面板尺寸并最小化平移，避开其他分组与工作区边界；用户手动缩放面板时不弹回）。**2026-12-21 第二轮用户复测**：自动整理面板扩展修复通过，随后反馈三个问题——回收站图标未被自动整理进分组框、拖动分组框时图标延迟到松手才移动、把回收站拖入「文件夹」后拖动分组框回收站不跟随；已修复（虚拟图标 Key 化支持分组与移动、拖动 / 缩放面板实时排布图标、批量移动图标并保留中间自移动目标防止误判），待用户用新安装包再次复测；其余兼容项（多屏不同 DPI、热插拔、锁屏唤醒、UAC 等）仍待补测。
> - **M5.6 安装包**：`DesktopOrganizer.App.csproj` 版本升至 `1.0.0`；新增 `installer/publish.ps1`（`dotnet publish -c Release -r win-x64 --self-contained true`，已实测发布成功）与 `installer/DesktopOrganizer.iss`（按用户安装无需管理员权限，开始菜单快捷方式 + 可选桌面快捷方式，安装后可启动；卸载时结束进程、删除 `HKCU\...\Run\DesktopOrganizer` 启动项，并通过 `SuppressibleMsgBox` 询问是否删除 `%AppData%\DesktopOrganizer` 用户数据，默认保留，静默卸载不阻塞）。2026-12-21 使用本机已安装的 Inno Setup 7.1.1 编译成功，生成 `dist/DesktopOrganizer-Setup-1.0.0.exe`（约 47.7 MB，`dist/` 已加入 `.gitignore`）。
> - **M5.6 本机单屏安装 / 卸载实测（2026-12-21，通过）**：静默安装（`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`）退出码 0，安装至 `%LocalAppData%\Programs\DesktopOrganizer`（418 个文件，`DesktopOrganizer.exe` 文件版本 1.0.0.0、`unins000.exe` 存在），创建开始菜单快捷方式「Desktop Organizer」，默认不创建桌面快捷方式（符合默认不勾选）；启动已安装程序后进程存活、主窗口「Desktop Organizer」正常显示，日志记录 v1.0.0 启动、4 个默认分组创建、桌面分组层初始化完成；通用设置页点击「开启开机启动」后注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\DesktopOrganizer` 写入 `"<安装目录>\DesktopOrganizer.exe" --autostart` 且按钮切换为「关闭开机启动」；小组件页添加「数字时钟」后新增组件顶层窗口并记录日志；应用保持运行时执行静默卸载，退出码 0，`taskkill` 结束进程，安装目录、开始菜单快捷方式、卸载注册表项与开机启动项全部清除，`%AppData%\DesktopOrganizer` 用户数据按默认保留（静默弹窗默认选择「否」）；测试产生的 AppData 与临时日志已清理。
> - **M3.6 自动整理兼容性修复（2026-12-21，`feature/m5-release`）**：新增 `GroupAutoFitLayout`（Core 纯函数），在分组内容区可用槽位不足时计算可容纳全部图标的面板边界（优先保持原位置仅扩展，必要时按原生网格平移，避开其他分组、图标占用槽位与工作区边界）；`DesktopLayoutCoordinator.ArrangeGroupIconsCoreAsync` 增加 `allowAutoGrow`（自动整理外部变更、拖入新图标、启动恢复、展开 / 显示分组时启用；用户手动拖动缩放面板时禁用，避免与用户操作冲突），扩展后写回数据库并刷新面板；新增 4 项 `GroupAutoFitLayout` 测试（125% DPI 9 图标场景、原位扩展、避开其他分组与占用槽位、工作区无法容纳返回 null）与 2 项协调器测试（自动整理扩展面板排入全部图标、用户缩小面板不自动弹回）。
> - **虚拟图标与拖动跟随修复（2026-12-21，`feature/m5-release`）**：`DesktopIconInfo` 新增 `ItemKey`/`Key`（文件系统图标为文件路径，系统虚拟图标为 `shell:<PIDL 十六进制>`，PIDL 字节跨进程稳定已验证）；`DesktopShellSession` 按 Key 移动图标（`MoveItemByKey` 支持虚拟 PIDL），`ShellDesktopIconHost` 快照与移动事件纳入虚拟图标并支持批量移动 `SetIconPositionsAsync`、保留连续自移动目标序列避免实时拖动中的中间位置被误判为用户拖动；`AutoOrganizeService` 纳入虚拟图标分类与归属；协调器统一以 Key 对账 / 归属 / 排布，拖入分组时回收站等虚拟图标可正常归组并随分组移动。拖动 / 缩放实时跟随：`IDesktopGroupPanelHost` 新增 `BoundsChanging` 事件（`WpfDesktopGroupPanelHost.UpdateDrag` 约 30ms 节流触发），协调器合并最新边界后以临时分组副本排布图标（不落库、不重建面板），拖动结束 `BoundsChanged` 落库并最终排布，过期预览按版本号丢弃；排布改为批量移动并跳过已在目标槽位的图标，晶格原点改为按图标坐标对单元格间距取模以在拖动中保持稳定。新增测试：自动整理包含虚拟图标预览 / 应用（更新 2 项）、虚拟图标拖入分组并随分组移动、拖动中实时预览不落库 / 结束后落库（2 项）。
> - **M5.5 多显示器实测记录（2026-12-21，Win11 主机）**：环境为主屏 DISPLAY1 2560×1600@150%、副屏 DISPLAY2（外接 L24-4e）1920×1080@60Hz@100%，副屏位于主屏左侧偏移 (-1920,261)。实测通过：① 双屏启动识别两台显示器，默认 4 分组落在主屏正确位置；② 跨屏拖动「常用软件」分组主屏→副屏（150%→100%），拖动中图标实时跟随，松手保存 MonitorId=DISPLAY2、相对坐标 (200,100)，3 个测试图标落入副屏面板；③ 副屏 100% DPI 下组内拖动图标重排、按位置排序并重排正确；④ 断开副屏（SetDisplayConfig 仅内屏）分组迁移主屏空白区域 (822,100) 并避开已有图标与其它分组，归属保留、3 个图标排入迁移后面板，恢复副屏后分组回到 (200,100) 原位置、图标回副屏框内；⑤ 副屏分辨率 1920×1080→1280×720，越界分组钳制为 (800,132) 并保存，归属保留、图标排入钳制后面板；恢复 1920×1080@60Hz 后分组保持在钳制位置。测试中发现并修复 4 个多屏缺陷：副屏图标单元格间距未按显示器 DPI 换算（`GetSpacing` 返回主屏 115×117，副屏实际为 77×78，导致排布错位）；显示器断开 / 分辨率缩小时系统自动搬移图标被误判为用户拖动而误删归属（增加显示器签名与 2s 抑制窗口、旧显示器缺失过滤、按图标所属显示器过滤命中分组）；迁移落点会盖住主屏已有图标（`GroupAutoFitLayout.FindBounds` 新增 `avoidOccupiedArea` 优先选择空白区域）；目标显示器暂无图标时无法推导晶格原点（按 DPI 比例换算单元格尺寸并在首次移动后按实际位置校正）。新增 4 项测试（副屏单元格间距、断开迁移保留归属并恢复、分辨率变化保留归属并钳制、避开已占用区域）。测试文件、AppData 已清理，桌面图标与双屏布局已恢复。仍待人工验证：切换主显示器、动态修改缩放比例（125%/200% 等）、锁屏 / 睡眠唤醒、UAC、其它桌面工具共存。
> - **M5.7 测试**：`Core.Tests` 59 + `Desktop.Tests` 48 + `Widgets.Tests` 12 = **119 项全部通过**，`dotnet build DesktopOrganizer.slnx` 0 错误 0 警告；Release win-x64 自包含发布构建通过。**2026-12-21 发布 `v1.0.0`**：已合并 `feature/m5-release` 到 `main`、打附注标签 `v1.0.0` 并创建 GitHub Release（附 `DesktopOrganizer-Setup-1.0.0.exe` 安装包与更新说明）；切换主显示器、动态缩放比例、锁屏唤醒、UAC、其它桌面工具共存等未验证项作为已知环境限制记录，留待后续版本补测。
> - **M5 评审缺陷修复（2026-12-21，`fix/m5-review-defects`）**：依据 [M5_REVIEW.md](M5_REVIEW.md) 逐项核实并修复：**M5-1（中）** 保留 `DesktopItems.FilePath` 列名兼容，在 Core 模型新增 `DesktopIconInfo.VirtualKeyPrefix = "shell:"` 常量，`ShellFileService` 全部文件操作入口（打开 / 定位 / 重命名 / 删除到回收站）对 `shell:` 虚拟图标 Key 抛出 `NotSupportedException`，同步在 `INTERFACES.md` 4.3 与 DDL 注释说明该列实际存储 `DesktopIconInfo.Key`（文件路径或 `shell:<PIDL 十六进制>`）；**M5-2（高）** 补充虚拟图标 Key 专项测试（归属写入、Reload 对账保留、Removed 移除、自动整理已覆盖），并在本机实测 `此电脑 / 回收站 / 控制面板` 的 `shell:<PIDL>` Key 跨进程及重启 Explorer 前后完全一致（完整重启系统未执行，Key 由 CLSID 决定具有确定性）；**M5-3（中，M4 遗留）** `WpfDesktopGroupPanelHost` 标题栏右键菜单在全局「锁定桌面布局」时将重命名 / 折叠展开 / 删除分组置灰（`MF_GRAYED | MF_DISABLED`），仅保留锁定开关，并在命令执行处增加防御校验；**M5-4（低）** `Renamed` 事件兜底对 `shell:` 虚拟图标沿用原显示名，不再用 `Path.GetFileName` 生成 `shell:XXXX` 乱码。新增 4 项测试（`ShellFileService` 拒绝虚拟图标 Key 1 项；协调器虚拟图标对账保留、移除、Renamed 兜底 3 项）；全量测试 `Core.Tests` 59 + `Desktop.Tests` 52 + `Widgets.Tests` 12 = **123 项全部通过**，`dotnet build DesktopOrganizer.slnx` 0 错误 0 警告。观察项 4.1（安装包体积）、4.2（卸载 `taskkill /F` 触发异常恢复日志）、4.3（未验证环境项）按评审建议保留记录，不在本次修复范围。**2026-12-21 已合并 `main` 并打附注标签 `v1.0.1`**（版本号同步升至 1.0.1，安装脚本输出名更新为 `DesktopOrganizer-Setup-1.0.1.exe`；GitHub Release 尚未创建，如需发布可另行执行）。
>
> **M5.1 实现记录（2026-12-19，`feature/m5-release`）**：新增 `RegistryAutoStartService`（`Infrastructure/Windows`），读写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下 `DesktopOrganizer` 项，命令行格式 `"<exe>" --autostart`；`IsEnabledAsync` 以注册表实际状态为准并与当前可执行文件路径比对（程序目录迁移后旧路径不误判为已开启）。通用设置页显示实际状态（已开启 / 未开启）与「开启开机启动 / 关闭开机启动」按钮，切换时同步注册表与 `AppSettings.autoStart`；`--autostart` 启动时主管理窗口保持隐藏、静默驻留系统托盘。新增 2 项测试（使用临时 HKCU 子键隔离，不污染真实启动项并自动清理）：读写与移除启动项、路径变化后不误判并覆写。真机验证：界面开启后注册表写入正确命令行且 `autoStart=true`；`--autostart` 启动进程存活、主窗口不可见并记录「以开机启动模式运行」；正常重启后回显「已开启」；界面关闭后启动项移除、`autoStart=false`；测试结束已清理启动项与测试数据。全量测试 `Core.Tests` 59 + `Desktop.Tests` 34 + `Widgets.Tests` 12 = **105 项全部通过**，构建 0 错误 0 警告。

#### M5.2 多显示器适配完善

1. 监听显示器变化事件（`WM_DISPLAYCHANGE`、DPI 变化、显示器热插拔 / 排列变化），重新枚举显示器并刷新分组面板与组件位置。
2. 显示器移除时：属于该显示器的分组与组件迁移回主显示器可视区域，不丢失数据；显示器恢复时优先回到原显示器原位置。
3. 分辨率 / DPI 变化后：按记录坐标校验是否越界，越界时钳制到工作区内并保存。
4. 坐标基准复核：所有持久化坐标均为「相对所属显示器左上角的物理像素」，显示器排列变化不影响相对位置语义。

#### M5.3 异常退出与恢复

1. 启动时在 `%AppData%\DesktopOrganizer\cache\session.lock` 写入会话标记（含进程 ID、启动时间）；正常退出时删除。
2. 启动时若发现 `session.lock` 残留，判定上次为异常退出：
   - 记录异常退出日志；
   - 清理可能残留的窗口 / 托盘资源（系统已随进程回收）；
   - 重新初始化桌面层并以数据库为准对账当前桌面图标，恢复分组面板与组件；不弹出破坏性操作。
3. 注册全局未处理异常捕获（`DispatcherUnhandledException`、`AppDomain.UnhandledException`、`TaskScheduler.UnobservedTaskException`）：写入日志 → 尽力恢复原生桌面可见状态（确保图标未被隐藏、面板窗口关闭）→ 释放单实例锁 → 提示用户并退出。
4. 验证：强制结束进程、在拖拽 / 折叠 / 隐藏操作过程中结束进程，重启软件与原生桌面均正常。

> 前置说明：全局异常捕获与 `session.lock` 会话标记已作为 M2 前置项在 M1 补齐（评审 P-1 / P-2）；M5.3 在此基础上补齐桌面层恢复动作（由桌面层注册恢复原生图标可见性与面板状态）并完成强制结束进程回归验证。

#### M5.4 低资源占用优化

1. 目标指标（【设计决策】，在 M5 实测基线后确认）：
   - 空闲状态 CPU 占用：平均 ≤ 1%；
   - 不进行逐帧渲染 / 动画；无桌面变更事件时不轮询 Shell。
2. 优化项：
   - 桌面图标同步仅由 Shell 事件触发；拖拽期间使用低频检测，拖动结束立即同步；
   - 数据库写入合并：拖动 / 缩放结束、设置变更后写库，避免高频写盘；
   - 隐藏的面板与组件不保留刷新定时器；
   - 日志按天滚动并清理超过保留天数的文件。
3. 记录空闲与操作场景下的 CPU、内存基线数据，作为验收依据。

#### M5.5 Windows 10 / 11 兼容性测试

测试矩阵（至少覆盖）：

| 项目 | 覆盖范围 |
| --- | --- |
| 操作系统 | Windows 10 22H2 x64、Windows 11 x64（至少 2 个版本） |
| DPI 缩放 | 100%、125%、150%、200% |
| 显示器 | 单显示器、双显示器不同 DPI、切换主显示器、修改分辨率、拔插显示器 |
| Explorer | 手工重启 Explorer、Explorer 崩溃恢复、`Win+D` 显示桌面 |
| 系统状态 | 锁屏 / 睡眠唤醒、注销重新登录（开机启动）、UAC 提权窗口弹出 |
| 冲突场景 | 与常见壁纸软件 / 桌面工具共存时基础功能不崩溃（记录已知限制） |

每项形成「通过 / 已知问题 / 修复后通过」记录，阻断性问题清零后才可发布。

#### M5.6 安装包制作（`installer/`）

1. 发布配置：`Release`、`win-x64`、自包含部署（【设计决策】D-5，默认让用户无需单独安装 .NET 运行时；若体积不可接受可评审改为依赖运行时）。
2. 安装包工具候选：Inno Setup / WiX（D-5 确认）；安装过程无需管理员权限（按用户安装）或提供明确的权限说明。
3. 安装内容：程序文件、开始菜单快捷方式（可选桌面快捷方式）、卸载程序；安装完成后可选启动。
4. 卸载清理：
   - 移除程序文件、快捷方式、开机启动注册表项；
   - 用户数据目录 `%AppData%\DesktopOrganizer` 默认保留并提示，可由用户勾选一并删除；不残留运行中的进程与托盘图标。
5. 版本号与发布：版本 `1.0.0`，打标签 `v1.0.0`，在 GitHub Releases 附安装包与更新说明。

#### M5.7 测试与 M5 验收

**M5 验收清单**：

- [x] 开启「开机启动」后注销 / 重新登录，软件自动启动并恢复分组与组件布局（M5.1 已真机验证注册表项写入 / 移除、`--autostart` 静默驻留托盘与托盘唤起；实际注销重新登录需系统会话切换，以等价的 `--autostart` 启动路径验证）
- [x] 多显示器热插拔、分辨率与 DPI 变化后分组与组件位置正确或回到可视区（M5.2 已实现 `WM_DISPLAYCHANGE` / `WM_SETTINGCHANGE` 600ms 去抖监听，分组与组件缺失显示器迁移主屏并记忆原位置、恢复后还原、越界钳制；2026-12-21 Win11 主机双屏实测通过：副屏 100% DPI 网格排布与组内排序、断开副屏迁移主屏空白区并保留归属、恢复副屏还原原位置、副屏分辨率 1920×1080→1280×720 钳制并保存，详见 M5.5 多显示器实测记录）
- [x] 强制结束进程后重启软件，分组、图标归属、组件布局全部恢复，原生桌面完好（真机强制结束进程后 `session.lock` 残留、重启日志记录「检测到上次会话异常退出，将执行恢复对账」、桌面分组层重建、2 个小组件恢复；`TryRestoreNativeDesktopState` 在致命异常时关闭面板与组件窗口）
- [x] 空闲 CPU 平均 ≤ 1%，无逐帧刷新；内存占用处于合理范围并记录基线（M5.4 实测：无组件 0.31%–0.42% / 129–131 MB；1 数字时钟 + 1 日历可见 0.52%–1.25% / 175–180 MB；数字时钟日期行仅在日期变化时更新，组件隐藏停止定时器，无逐帧动画）
- [x] Windows 10 / Windows 11 兼容性测试矩阵无阻断性问题（当前环境 Win11 26H2 x64 单屏 2560×1600@150% 通过；Windows 10 x64 虚拟机 125% 缩放安装 / 启动 / 开机启动 / 卸载及自动整理修复已通过用户复测；Win11 主机双屏（主屏 2560×1600@150% + 外接屏 1920×1080@100%）启动、跨屏拖动实时跟随、副屏 100% 网格排布与组内排序、副屏断开迁移与恢复、副屏分辨率 1920×1080→1280×720 钳制均通过（修复 4 个多屏缺陷，详见 M5.5 多显示器实测记录）；切换主显示器、动态修改缩放比例、锁屏唤醒、UAC、其它桌面工具共存等作为已知未验证环境项记录，随 v1.0.0 发布）
- [x] 安装包可正常安装、启动、卸载；卸载后无残留进程、快捷方式与启动项（2026-12-21 使用 Inno Setup 7.1.1 编译 `dist/DesktopOrganizer-Setup-1.0.0.exe` 并完成本机单屏静默安装 → 启动已安装程序 → 基础功能与开机启动 → 应用运行中静默卸载全流程实测：安装目录 / 开始菜单快捷方式 / 版本 1.0.0 / 默认 4 分组 / 添加数字时钟 / Run 启动项写入与清除均通过，卸载后无残留进程、程序文件、快捷方式、卸载项与启动项，用户数据默认保留；用户另在 Windows 10 x64 虚拟机内实测安装、启动、开机自动启动与卸载均正常）
- [x] 第 2.1 节 13 项必须完成的功能逐项验收通过（M1–M4 已逐项验收；M5.1–M5.4 补充验证开机启动、异常恢复与资源基线）
- [x] 第 2 节「第一版明确不做的功能」确认未引入（未引入云同步、账号、AI、天气、壁纸商店、Wallpaper Engine 渲染引擎、复杂日程、任务栏修改）
- [x] `dotnet build DesktopOrganizer.slnx` 0 错误、0 新增警告
- [x] 发布 `v1.0.0` 标签与 GitHub Release（2026-12-21：`feature/m5-release` 合并 `main`，打附注标签 `v1.0.0`，创建 GitHub Release 并上传 `DesktopOrganizer-Setup-1.0.0.exe` 与更新说明）

---

### M6 壁纸扩展（v1.1.0，M6.1 / M6.2 已发布；M6.3 其他小组件待后续）

**对应原方案**：阶段六 —— DDW 动态壁纸；Wallpaper Engine 资源管理；壁纸切换和播放控制；便签、待办事项等其他小组件。
**验收目标（原方案）**：在不破坏已有功能的情况下扩展新的模块。

> **2026-12-21 发布记录（版本号 1.1.0）**：M6.1 / M6.2 已实现并接入主窗口新增的「壁纸」管理页；M6.3 便签 / 待办小组件尚未实现，保留后续迭代。`feature/m6-wallpapers` 已合并 `main`，打附注标签 `v1.1.0` 并创建 GitHub Release（附安装包 `DesktopOrganizer-Setup-1.1.0.exe`）。

#### M6.1 DDW 动态壁纸

1. 用户导入 `.ddw` 文件（ZIP 压缩包，包含图片与 JSON 元数据，代表按一天不同时段切换的动态壁纸主题）。
2. 解析压缩包 → 读取 JSON 中的主题元数据 → 提取对应时间段的壁纸图片 → 根据系统时间自动选择图片 → 自动设置 Windows 桌面壁纸。
3. 静态壁纸设置使用 Windows 官方 `IDesktopWallpaper` 接口，支持指定显示器设置壁纸。
4. 不开发复杂动态视频渲染引擎，只实现 DDW 文件解析与定时切换；导入后支持离线使用。

#### M6.2 Wallpaper Engine 本地资源管理

1. 扫描本地 Wallpaper Engine 资源目录：`Steam/steamapps/workshop/content/431960/`（431960 为 Wallpaper Engine 的 Steam 应用 ID）。
2. 获取壁纸名称、预览图、类型、所在路径、来源、是否已安装；读取每个资源目录中的 `project.json` 元数据与预览图。
3. 用户选择壁纸后调用 Wallpaper Engine 官方命令行（由 Wallpaper Engine 负责实际播放）：
   - 示例：`wallpaper64.exe -control openWallpaper -file "D:\Wallpaper\project.json"`；
   - Scene 类型壁纸可用 `.pkg` 文件作为资源路径；官方还提供 `-playInWindow` 等参数；
   - Scene 资源为打包文件，**不自行解析渲染**；Wallpaper Engine 定位为可选的外部播放引擎，而非软件必须自带的功能。
4. 技术边界对照：

   | 对比项 | DDW | Wallpaper Engine |
   | --- | --- | --- |
   | 资源形式 | 压缩包、图片、JSON | Scene、Video、Web 等 |
   | 是否自行解析 | 可以 | 主要解析索引及元数据 |
   | 是否需要外部引擎 | 不需要 | 建议调用 Wallpaper Engine |
   | 是否需要联网 | 导入后可以离线使用 | 已下载资源可以离线使用 |
   | 开发难度 | 中低 | 中高 |

#### M6.3 其他小组件

- 便签、待办事项等组件按 `IDesktopWidget` 统一接口接入 `Widgets/WidgetManager`，不修改组件管理系统架构。

#### M6 实现记录（v1.1.0）

- **M6.1 DDW 动态壁纸**：
  - `DdwThemeParser` 解析 `.ddw`（ZIP 内 JSON 元数据 + `imageFilename` 通配图片）以及解压后的主题文件夹（根目录 `theme.json` + 图片，兼容 WinDynamicDesktop 本地主题目录）；`DdwTimeSelector` 按固定本地时段选图（日出 06:00–08:59、白天 09:00–16:59、日落 17:00–18:59、夜间 19:00–05:59，各时段内按进度顺序取图），返回下一次切换时间；
  - `DdwWallpaperProvider` 管理本地主题库（`%AppData%\DesktopOrganizer\wallpapers\ddw`）：支持三种放置方式——根目录平铺 `.ddw`、任意子文件夹内的 `.ddw`、解压后的 `theme.json` 主题文件夹（递归扫描，按相对路径生成稳定 Id）；导入校验并复制 `.ddw`、扫描生成预览图（`cache\wallpapers\ddw\*_preview.*`）、按时间提取当前图片到缓存并调用 `WindowsDesktopWallpaperService`（官方 `IDesktopWallpaper` COM，支持 `monitorId` 指定显示器，失败回退 `SystemParametersInfo`）设置桌面壁纸、删除主题（文件或文件夹）保留已应用缓存；
  - `WallpaperManager` 持久化当前激活主题到 `wallpapers\state.json`，启动时恢复 DDW 主题并安排下一次自动切换定时器；应用退出释放定时器。
- **M6.2 Wallpaper Engine 本地资源管理**：
  - `WallpaperEngineScanner` 通过 `HKCU\Software\Valve\Steam\SteamPath` 与 `libraryfolders.vdf` 定位全部 Steam 库，扫描 `steamapps\workshop\content\431960\*\project.json`，读取名称 / 类型 / 预览图 / 描述 / 路径 / 来源；定位 `wallpaper64.exe`；
  - `WallpaperEngineProvider` 扫描根目录优先包含软件本地壁纸库 `%AppData%\DesktopOrganizer\wallpapers\wallpaper-engine`（每个壁纸一个文件夹，内含 `project.json`），再合并 Steam 创意工坊目录，按资源 Id 去重且本地壁纸库优先；只解析索引与元数据，不解析渲染 Scene / `.pkg`；应用时调用官方命令行 `wallpaper64.exe -control openWallpaper -file "<project.json>"`，未找到 Wallpaper Engine 时抛出明确错误提示。
- **壁纸管理界面**：主窗口左侧导航新增「壁纸」页（`WallpapersView` / `WallpapersViewModel`）：新增「打开壁纸文件夹」按钮（直接打开 `wallpapers` 目录，内含 `ddw` 与 `wallpaper-engine` 子目录）、导入 `.ddw`、重新扫描、当前壁纸摘要、DDW 与 Wallpaper Engine 资源卡片（预览图、类型、来源、路径、应用 / 删除）、当前使用标记；列表刷新原地更新行，避免滚动跳动与重复解码预览图。
- **测试与真实素材实测**：
  - 新增 `tests/Wallpapers.Tests`（25 项：DDW 压缩包 / 解压文件夹解析与无效包、时段选择边界与回退、导入 / 扫描 / 应用 / 删除、子文件夹 `.ddw` 与解压主题文件夹扫描、Wallpaper Engine 元数据扫描与本地壁纸库合并去重、命令行参数、状态持久化与恢复），全量 `Core.Tests` 59 + `Desktop.Tests` 52 + `Wallpapers.Tests` 25 + `Widgets.Tests` 12 = **148 项全部通过**，构建 0 错误 0 警告；
  - 真实素材：从 WinDynamicDesktop 主题目录获取免费 DDW 主题 `Big Sur #1`（5K，16 张图片，157 MB），把本机 WinDynamicDesktop 的 `Dynamic 7` 主题打包为 `.ddw`，并将本机 WinDynamicDesktop 的 `Peak` 主题文件夹直接作为解压主题测试；本机 Wallpaper Engine 创意工坊库扫描到 95 个本地资源；
  - 实测：按统一壁纸库目录放置「平铺 `Big Sur #1.ddw` + 子文件夹 `FolderTheme\Dynamic7.ddw` + 解压文件夹 `Peak` + 本地 `wallpaper-engine\2577752128`（与 Steam 库同 Id，验证本地优先覆盖）」，壁纸页正确显示 3 个 DDW + 95 个 Wallpaper Engine 资源（本地路径生效）；「打开壁纸文件夹」按钮成功打开 `wallpapers` 资源管理器窗口；应用解压文件夹主题 `Peak` 后 Windows 实际桌面壁纸切换为 `Peak_active_1.jpg`、状态文件保存为 `Peak`；重启应用自动恢复 DDW 主题并重新设置当前时段壁纸；应用 Wallpaper Engine 资源成功启动 `wallpaper64.exe` 并传入 `-control openWallpaper -file` 参数；测试结束后已恢复原桌面壁纸并清理测试数据。
  - 测试素材保存在 `.workbuddy\wallpapers\ddw`（已 gitignore，仅本地测试使用，未提交仓库）。
- **M6 评审缺陷修复（2026-12-21，`fix/m6-review-defects`）**：依据 [M6_REVIEW.md](M6_REVIEW.md) 逐项核实并修复：**M6-1（中）** `WallpaperEngineScanner` 新增 `ResolvePreviewPath`，对第三方 `project.json` 的 `preview` 字段归一化后校验仍位于资源目录内（拒绝相对越界与绝对路径），非法或不存在返回 `null`；**M6-2（中）** 更新 `IWallpaperProvider` 接口注释为 M6 已启用状态，删除无引用的 `NullWallpaperProvider` 空实现，同步修正 `INTERFACES.md` 说明；**M6-3（中）** `WallpaperManager.Dispose()` 清理 `StateChanged` 订阅者，`WallpapersViewModel` 实现 `IDisposable` 并在 `App.xaml.cs` 三处退出路径中先于管理器释放；**M6-4（低）** 壁纸页说明补充「使用固定时段，不按地理位置计算真实日出日落」。新增 2 项测试（预览图路径越界 / 绝对路径拒绝、Dispose 清理 StateChanged 订阅者）；全量测试 `Core.Tests` 59 + `Desktop.Tests` 52 + `Wallpapers.Tests` 27 + `Widgets.Tests` 12 = **150 项全部通过**，构建 0 错误 0 警告。观察项 4.1（异常元数据去重排序）、4.2（递归删除确认框显示完整路径）按评审建议保留记录，不在本次修复范围；M6.3 前置障碍（`WidgetWindow` 的 `WS_EX_NOACTIVATE` 使便签 / 待办无法输入）待 M6.3 开工前决策。**2026-12-21 已合并 `main`、打附注标签 `v1.1.1` 并创建 GitHub Release**（版本号同步升至 1.1.1，安装脚本输出名更新为 `DesktopOrganizer-Setup-1.1.1.exe`）。

#### M6 验收标准

- [x] 新增壁纸模块与组件不破坏 M1–M5 已有功能（回归验收清单全部通过；148 项自动化测试全部通过）
- [x] 自带功能（桌面整理、时钟、日历、托盘、布局保存）不受壁纸模块启用与否影响
- [ ] M6.3 便签 / 待办事项等其他小组件（待后续迭代）

---

## 6. 测试与验证策略

| 层级 | 范围 | 方式 |
| --- | --- | --- |
| 纯逻辑单元测试 | 自动分类规则、分组命中判定、网格排布、日历网格、时钟格式化、配置序列化 | xUnit（`Core.Tests` / `Desktop.Tests` / `Widgets.Tests`） |
| 数据访问测试 | 4 张表 CRUD、外键级联、`AppSettings` 读写、`user_version` | 临时文件 SQLite 数据库 |
| 集成 / 手工验证 | 原生桌面集成、拖拽、Explorer 重启、多显示器、组件交互 | 按每个里程碑验收清单逐项人工验证并记录 |
| 兼容性与性能测试 | Win10/11、DPI、多显示器、空闲资源占用 | M5 测试矩阵与性能基线记录 |

验证要求：

- 每个里程碑结束，测试工程必须全部通过，`dotnet build DesktopOrganizer.slnx` 0 错误、0 新增警告；
- 涉及界面的改动必须由开发者先运行程序自测（检查布局、字体、显示效果），确认无异常后再交付验收；
- 手工验证涉及真实桌面文件时，使用测试目录中的测试文件（可先复制若干文件到桌面测试），避免操作重要数据；
- 每个里程碑验收结果记录在对应 PR 描述或里程碑记录中，作为进入下一阶段的依据。

## 7. 风险清单

| 编号 | 风险 | 影响 | 应对措施 | 阶段 |
| --- | --- | --- | --- | --- |
| R1 | 原生桌面 Shell 集成在不同 Windows 版本 / 补丁上行为不一致 | 高：方案 A 无法稳定工作 | **已发生**：M2.0 POC-2 在 Win11 26H2 未通过（第三方同环境实测印证）。应对：方案选择见 D-11；底层适配完全隔离在 `ShellIntegration`；不在已停止支持的 23H2 / 24H2 上投入复测 | M2 |
| R2 | Explorer 重启或崩溃后 Shell 视图失效 | 高：分组与图标状态丢失 | 监听重启事件、重新获取视图与重试机制、按数据库对账恢复；纳入 M2 验收与自动恢复验证。**注**：若采纳方案 A′，覆盖层挂在 `SHELLDLL_DefView` 上，实测会在 `explorer.exe` 被杀后 0.03 秒内一并销毁且进程内难以察觉（`IsWindow` 仍为真、句柄已死），**该项验证必须提前到 M2 正式开发前完成**，不可延后 | M2 |
| R3 | 多显示器与 DPI 缩放导致面板 / 图标 / 组件坐标偏移 | 中：界面错位 | 统一「相对显示器左上角物理像素」坐标基准；PerMonitorV2；坐标换算封装并单测；M5 完整矩阵测试 | M2 / M5 |
| R4 | 与第三方桌面工具、壁纸软件共存冲突 | 中：层级或快捷键冲突 | M5 兼容性场景测试并记录已知限制；不依赖脆弱的窗口句柄假设 | M5 |
| R5 | 面板遮挡原生图标交互（右键、双击、拖拽） | 高：桌面文件无法正常使用 | 面板内容区点击穿透、不激活、不抢焦点；M2 / M3 逐项验证原生操作。**注**：若采纳方案 A′，覆盖层挂在 `SHELLDLL_DefView` 上且**不可带 `WS_EX_LAYERED`**（实测带上后整窗不渲染、整窗 alpha 也无法恢复），需用 `SetWindowRgn` 裁剪 + 内容区命中穿透实现 | M2 / M3 |
| R6 | 后台资源占用过高（刷新、轮询、日志写入） | 中：长期运行体验差 | 事件驱动同步；低频 / 对齐定时器；隐藏即停；写库合并；M5 量化验收 | M2–M5 |
| R7 | 软件异常退出留下损坏状态或破坏桌面 | 高：用户桌面不可用 | 会话标记 + 启动对账恢复；异常时尽力恢复原生桌面；不改源文件；M5 强制结束进程测试 | M5 |
| R8 | 需求蔓延导致工期与质量失控 | 中：偏离第一版范围 | 范围冻结；新需求记入 M6 待办；第 2.1 节与「明确不做」作为验收对照 | 全程 |
| R9 | 数据丢失或配置损坏 | 中：分组 / 组件布局丢失 | 数据库操作使用事务；配置缺失 / 损坏回退默认值并记日志；异常恢复以数据库为准对账 | M1–M5 |
| R10 | **对桌面壳层反向写操作导致用户图标全部消失**（方案 B / 策略 E 特有） | 极高：用户桌面不可用且难以自行恢复 | **避免采用**：方案 B 用 `FWF_NOICONS` 隐藏全部原生图标后，未分组图标也由软件绘制，软件崩溃时用户图标全部消失；第三方「策略 E」把 `SHELLDLL_DefView` 反向挂成子窗口，销毁宿主窗前若未先 `SetParent` 还原会带走图标层，且 Explorer 重启后进程内无法自愈（实测 0%）。本项目约束为**只读 + 挂载，不反向写壳层**（见第 2 节原则 5） | M2 |

## 8. 待确认的实现级决策

以下为原方案未明确到实现层、本文按建议默认值推进的事项。**在对应里程碑开始前由用户确认或调整**，确认后回写本文档并保持接口文档同步。

| 编号 | 事项 | 建议默认值 | 备选方案 | 状态 |
| --- | --- | --- | --- | --- |
| D-1 | 自动分类的目标分组 | 按 6 个分类创建 / 复用同名分组（应用程序、图片、文档、视频、文件夹、其他），仅处理未分组项目 | 将分类映射到 4 个默认分组，或在预览窗口允许用户为每个分类选择目标分组 | **已确认采用默认值**（2026-12-19） |
| D-2 | 主题选项与默认外观 | 深色（默认）/ 浅色 / 跟随系统；默认分组背景色 `#1F2A37`、透明度 0.60 | 仅深色 / 浅色；或增加多套预设主题 | **已确认采用默认值**（2026-12-19） |
| D-3 | 系统虚拟图标（此电脑、回收站、控制面板等） | 不参与分组与自动整理，保持原生位置 | 支持归入分组（需额外处理虚拟 PIDL，复杂度高） | **2026-12-21 按用户要求修订为支持**：以 `shell:<PIDL 十六进制>` 为稳定 Key 参与自动整理、拖入分组与随分组移动（原生位置释放规则同样适用） |
| D-4 | 托盘「检查更新」的 V1 行为 | 显示当前版本号并提供 GitHub Releases 页面链接，不实现后台自动更新 | 仅提示当前已是最新版本；或 V1 暂置灰 | **已确认采用默认值**（2026-12-19），M1 实现 |
| D-5 | 安装包工具与发布方式 | Inno Setup + 自包含 `win-x64` 发布（无需单独安装 .NET 运行时） | WiX Toolset；或依赖 .NET 10 运行时以减小体积 | **已确认采用默认值**（2026-12-19），M5 实施 |
| D-6 | 语言支持 | V1 仅简体中文，保留 `language` 配置项 | V1 即支持中 / 英双语 | 已按默认值执行（M1：简体中文） |
| D-7 | 单元测试框架 | xUnit | NUnit / MSTest | 已按默认值执行（M1：xUnit） |
| D-8 | 分组重名规则 | 不允许重名（不区分大小写，忽略首尾空白），最长 30 字符 | 允许重名，自动分类取最早创建的同名分组 | **已确认采用默认值**（2026-12-19，M3.1 实现）。理由：① 与 M3.6 自动整理直接耦合——`INTERFACES.md` 6.1 规定按分类中文名（应用程序 / 图片 / 文档 / 视频 / 文件夹 / 其他）复用或创建同名分组，其中「文件夹」与 M3.1 默认分组字面重叠，不允许重名时「存在则复用、不存在则创建」的语义才是确定的；② 允许重名会让「自动分类取最早创建的同名分组」变成用户无法理解的隐式规则，且界面上两个同名标题栏无法区分。<br>**实现约束**：在 `DesktopGroupService` 服务层用 `StringComparer.OrdinalIgnoreCase` 校验，**不在 `DesktopGroups.Name` 加 DB 唯一约束**——SQLite `COLLATE NOCASE` 仅覆盖 ASCII 大小写，中文分组名（全角 / 半角等）仍需服务层统一判定，DB 约束会给出与服务层不一致的报错。<br>**当前状态**：`DesktopGroupService.CreateGroupAsync` / `RenameGroupAsync` 均**未实现查重**（`NormalizeName()` 仅做 trim + 非空 + 30 字符长度校验），M3.1 需补齐 |
| D-9 | 隐藏全部组件 / 分组时图标处理 | 折叠分组时组内图标**移回桌面自由区**（非隐藏），归属记录保留；展开时按记录移回分组内容区 | 仅隐藏面板而保持图标在分组区域位置不动 | **已确认（2026-12-19，M3.3 实现）**：POC-6 结论：原生图标无法单独隐藏（移出屏幕被钳制），故折叠语义改为「移动」而非「隐藏」。<br>**落点规则与冲突处理**：折叠时按 `SortOrder` 将组内图标依次移回所属显示器桌面自由区的空网格槽位（工作区内，排除已占用槽位与分组面板区域）；槽位选择**冲突时优先保留用户位置**（不覆盖任何其他图标已占用的槽位）。<br>**折叠期间用户手动移动图标**：**以用户最后位置为准**——不自动拉回；拖入其他展开分组则改归该组，停留在自由区则视为移出分组（归属记录随之移除）。<br>**展开时**：面板恢复尺寸，按归属与 `SortOrder` 将仍在组内的图标移回内容区（同样避开已占用槽位）。 |
| D-10 | 空闲资源占用目标 | 空闲 CPU 平均 ≤ 1%；不设硬性内存上限，M5 记录基线 | 设定具体内存上限（如 ≤ 200 MB） | 待确认（M5 开始前） |
| D-11 | **M2 桌面集成方案选择**（POC-2 未通过后新增） | **方案 A′**：原生图标 + `SHELLDLL_DefView` 上方镂空覆盖层；放弃「图标后方半透明背景」，改为不透明标题栏 / 边框 + 圆角裁剪；折叠语义改为图标移回自由区（见 D-9） | 方案 B（`FWF_NOICONS` 隐藏原生图标 + 自建显示层）；方案 A 兼容性复测 | **已确认采用方案 A′**（2026-12-19；定向验证通过，M2.1–M2.7 已按此修订）。<br>**`Opacity` 语义已确认（2026-12-19，M3 实施）：V1 从分组外观中移除透明度控件，字段保留但不暴露给用户。** 理由：① 方案 A′ 下 `WS_EX_LAYERED` 不可用（带上后整窗不渲染、整窗 alpha 也无法恢复，见 [M2_POC_RESULTS 第 10.3 节](M2_POC_RESULTS.md#103-半透明限制的归属修正修正第-8-节对方案-a-的评价)），「不生效 / 仅标题栏明暗 / 伪称半透明」三个候选中前两个等于没有功能、第三个违反 M3.4「不得伪称已实现桌面半透明」；② 暴露一个拖了没反应的滑块会让用户以为软件损坏。<br>**字段保留不删**：`DesktopGroup.Opacity`、DDL 列、`DesktopGroupPanel.Opacity` 全部保留，将来若找到可行方案或切换方案 B 无需数据迁移。<br>**配套修订**：`AppearanceViewModel.PlannedFeatures` 中「分组透明度：0%–100% 实时预览并保存」需删除或改写；M3.4 第 2 条「透明度控件的最终形态在 M3 实现前确认」可关闭。<br>**例外**：M4 小组件不受此限制——`WidgetHost` 为独立顶层窗口（不在 `DefView` 下），可正常用 `WS_EX_LAYERED` 做半透明，`INTERFACES.md` 6.4 的 `backgroundOpacity` 契约仍然有效。V1「透明度设置」功能由小组件承载，仅分组不具备，验收时按此对照 |

> 除上表事项外，所有功能、范围、阶段顺序、验收目标均以 [`桌面整理开发.pdf`](../桌面整理开发.pdf) 为准；实现中发现新的范围性问题时，先记录并确认，不自行扩展。
