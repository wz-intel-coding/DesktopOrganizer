# Desktop Organizer

> 轻量级 Windows 桌面整理工具 —— 让 Windows 桌面更整洁，同时保留原生桌面操作习惯。

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)
![.NET](https://img.shields.io/badge/.NET-10%20LTS-512BD4)
![UI](https://img.shields.io/badge/UI-WPF%20%2B%20XAML-68217A)
![Database](https://img.shields.io/badge/storage-SQLite-003B57)
![Status](https://img.shields.io/badge/status-v1.1.1%20已发布-blue)

## 项目简介

Desktop Organizer 是一款轻量级的 Windows 桌面整理软件，定位为「集桌面图标分组、桌面小组件、个性化桌面管理于一体的 Windows 桌面工具」。

产品参考 iTop Easy Desktop 的核心思路，但只保留最核心、最实用的能力：不做账号系统、不做云同步、不做 AI、不做天气服务，也不做复杂的壁纸社区。第一版聚焦两个核心模块和一个管理入口：

| 组成 | 说明 |
| --- | --- |
| 桌面整理（一级核心） | 桌面分组、桌面图标管理、桌面自动整理 |
| 桌面小组件（一级核心） | 数字时钟、模拟时钟、桌面日历、统一组件管理 |
| 软件管理中心 | 分组与组件管理、外观设置、通用设置、系统托盘后台常驻 |

## 核心设计原则

1. **分组只改变桌面图标的显示和归属，不直接移动用户原本的文件。** 文件始终留在原路径（例如桌面目录），软件只在自己的数据库中记录图标归属哪个分组。
2. **优先基于 Windows 原生桌面图标做分组（方案 A）。** 保留原生图标的交互习惯，先完成底层技术验证，再决定是否启用备选方案 B（自建桌面显示层）。
3. **底层桌面适配独立封装。** 分组业务逻辑只依赖抽象接口，不依赖某一种桌面窗口实现。
4. **底层交互优先使用现代 Shell 接口。** 使用 `IShellView`、`IFolderView`、`IShellFolder` 等接口，不使用 `FindWindow + SysListView32 + LVM_*` 等脆弱方式修改桌面图标位置。
5. **不为界面美观牺牲性能。** 组件长期后台运行，采用事件驱动与低频刷新，时钟不逐帧刷新，日历不每秒重绘。
6. **第一版就建立统一组件接口 `IDesktopWidget`。** 后续增加天气、便签、待办等组件时无需重构组件管理系统。
7. **纯本地运行。** SQLite 保存所有本地配置，不需要前端框架、不需要服务器、不需要云端数据库。

## 第一版功能范围

### 必须完成的功能（共 13 项）

| 序号 | 功能 | 说明 |
| --- | --- | --- |
| 1 | 桌面分组管理 | 创建 / 改名 / 删除 / 移动 / 调整大小 / 折叠展开 / 锁定；内置常用软件、工作文件、文件夹、临时文件 4 个默认分组 |
| 2 | 图标分类和排序 | 组内图标拖拽排序；自动分类（应用程序 / 图片 / 文档 / 视频 / 文件夹 / 其他，预览确认后执行） |
| 3 | 数字时钟 | 时间、日期、星期、12 / 24 小时制、字体大小与颜色、背景透明度 |
| 4 | 模拟时钟 | 传统表盘风格、尺寸调整 |
| 5 | 桌面日历 | 月视图、当前日期高亮、上 / 下月切换、点击选中日期、星期起始日设置 |
| 6 | 透明度设置 | 分组背景透明度与颜色、主题；小组件背景透明度 |
| 7 | 系统托盘 | 托盘常驻与 7 项右键菜单；关闭管理窗口不退出，托盘退出才真正退出 |
| 8 | 多显示器支持 | 分组与组件按显示器分别保存位置与尺寸，适配多屏与 DPI |
| 9 | 桌面图标拖拽 | 拖入分组、拖出分组、分组间移动、组内排序 |
| 10 | 桌面文件操作 | 双击打开、右键系统菜单、重命名、删除到回收站、打开文件所在位置、自动检测桌面增删 |
| 11 | 小组件自由摆放 | 桌面拖动、尺寸调整、透明度、显示 / 隐藏、锁定、删除 |
| 12 | 布局自动保存 | 自动记录分组与组件的位置及配置，重启后恢复 |
| 13 | 开机启动 | 用户可自行开启或关闭，随 Windows 登录自动启动 |

功能设计中同时包含的配套能力：一键隐藏 / 显示全部分组与组件、单实例运行、DPI 适配、异常退出恢复、组内折叠展开与锁定。完整的接口、规则与实现细节见 [接口与数据设计](docs/INTERFACES.md) 与 [实现方案与里程碑计划](docs/IMPLEMENTATION_PLAN.md)。

### 第一版明确不做的功能

云同步、账号登录、AI 功能、天气服务、壁纸商店、Wallpaper Engine 渲染引擎、复杂日程管理、任务栏修改。

### 后续扩展（V1 仅预留接口，不实现具体功能）

- **DDW 动态壁纸**：导入 `.ddw` 压缩包，解析 JSON 元数据与分时段图片，按系统时间自动切换 Windows 桌面壁纸。
- **Wallpaper Engine 本地资源管理**：扫描 `Steam/steamapps/workshop/content/431960/` 本地资源，读取 `project.json`，通过官方命令行调用 Wallpaper Engine 播放（外部可选引擎，软件自身不渲染）。
- **其他小组件**：便签、待办事项等，按 `IDesktopWidget` 统一接口接入。

## 技术选型

| 技术 | 用途 |
| --- | --- |
| C# | 核心业务开发语言 |
| .NET 10 LTS | 运行时和基础框架（支持周期至 2028 年 11 月） |
| WPF | 主管理窗口、小组件界面 |
| XAML | UI 布局与样式 |
| MVVM | 项目架构和界面数据绑定 |
| Win32 API | 桌面窗口、窗口层级、显示器管理 |
| Windows Shell COM | 桌面文件、图标、文件操作 |
| SQLite | 本地分组、组件和设置数据 |
| JSON | 小组件个性化配置 |
| CommunityToolkit.Mvvm | MVVM 开发辅助 |
| Microsoft.Data.Sqlite | SQLite 数据库访问 |

不需要引入前端框架，不需要服务器，不需要云端数据库。

## 系统架构

```mermaid
flowchart TD
    App["Desktop Manager<br/>应用程序入口 / 生命周期 / 系统托盘"]
    Desktop["Desktop Module<br/>桌面分组管理"]
    Widget["Widget Module<br/>桌面组件管理"]
    System["System Module<br/>Windows 系统交互"]
    Wallpaper["Wallpaper Module<br/>未来扩展接口（V1 仅预留）"]
    Data["Data & Configuration<br/>SQLite 数据库 · JSON 配置 · 日志"]

    App --> Desktop
    App --> Widget
    App --> System
    App -. 预留 .-> Wallpaper
    Desktop --> System
    Widget --> System
    Desktop --> Data
    Widget --> Data
    System --> Data
```

| 模块 | 职责 |
| --- | --- |
| Desktop Manager | 应用程序入口、生命周期、系统托盘 |
| Desktop Module | 分组创建、图标归类、拖拽排序、桌面显示 |
| Widget Module | 时钟组件、日历组件、组件位置、组件样式 |
| System Module | Shell API、文件监控、多显示器、开机启动 |
| Wallpaper Module | 未来扩展接口：静态壁纸、DDW 解析、Wallpaper Engine、播放控制 |
| Data & Configuration | SQLite 数据库、JSON 配置、日志 |

## 规划项目目录结构

```text
DesktopOrganizer/
├── src/
│   ├── DesktopOrganizer.App/                 # 应用入口、主管理窗口、Views / ViewModels / Resources / Styles
│   │   ├── App.xaml
│   │   ├── MainWindow.xaml
│   │   ├── Views/
│   │   ├── ViewModels/
│   │   ├── Resources/
│   │   └── Styles/
│   ├── DesktopOrganizer.Core/                # 领域模型、接口、纯业务服务
│   │   ├── Models/
│   │   ├── Interfaces/
│   │   └── Services/
│   ├── DesktopOrganizer.Desktop/             # 桌面分组显示层、桌面图标、Shell 集成
│   │   ├── DesktopHost/
│   │   ├── DesktopGroups/
│   │   ├── DesktopItems/
│   │   └── ShellIntegration/
│   ├── DesktopOrganizer.Widgets/             # 小组件实现
│   │   ├── Clock/
│   │   ├── Calendar/
│   │   ├── WidgetManager/
│   │   └── WidgetHost/
│   ├── DesktopOrganizer.Infrastructure/      # 数据库、配置、日志、Windows 系统适配
│   │   ├── Database/
│   │   ├── Configuration/
│   │   ├── Logging/
│   │   └── Windows/
│   └── DesktopOrganizer.Wallpapers/          # 壁纸预留：V1 只建立接口和空实现
│       ├── Abstractions/
│       ├── DDW/
│       └── WallpaperEngine/
├── tests/
│   ├── Core.Tests/
│   ├── Desktop.Tests/
│   └── Widgets.Tests/
└── installer/
```

> 当前状态：M1 已完成（`m1-base-framework`）；M2 已按方案 A′（D-11）完成（`m2-desktop-integration`）；M3 桌面管理功能已完成并合并 `main`、打标签 `m3-desktop-management`（M3.1 默认 4 分组与管理页、M3.2 拖动 / 缩放 / 锁定、M3.3 折叠释放与组内排序、M3.4 主题与分组颜色、M3.5 隐藏 / 显示全部分组、M3.6 自动分类与预览、M3.7 `ShellFileService`、M3.8 管理页面完善；`Core.Tests` 57 + `Desktop.Tests` 34 = 91 项测试通过（含 M3 评审缺陷修复）；构建 0 错误 0 警告；多显示器 / Windows 10 真机验证留待 M5 兼容性测试阶段）。M3 评审缺陷（M3-1 ~ M3-3）已修复并合并 `main`；M4 小组件功能已完成真机验收、合并 `main` 并打标签 `m4-widgets`（WidgetHost、数字时钟、模拟时钟、桌面日历、WidgetManager、小组件管理页、托盘显隐与全局布局锁定；`Widgets.Tests` 12 + `Core.Tests` 57 + `Desktop.Tests` 34 = **103 项测试通过**，构建 0 错误 0 警告）。M5 开发完成待发布（`feature/m5-release`）：M5.1 开机启动、M5.2 显示器变化适配、M5.3 异常退出恢复、M5.4 低资源基线优化、M5.5 兼容性记录、M5.6 安装包（Inno Setup 7.1.1 编译出 `dist/DesktopOrganizer-Setup-1.0.0.exe`，已完成本机单屏静默安装 / 启动 / 基础功能 / 运行中卸载实测）均已完成；`Desktop.Tests` 增至 52，累计 **123 项测试通过**（含 M5 评审缺陷 M5-1~M5-4 修复及 4 项新增测试），版本号 1.0.0。Win10 x64 虚拟机（125% 缩放）安装 / 启动 / 开机启动 / 卸载及自动整理面板扩展修复复测通过；回收站虚拟图标参与整理 / 随分组移动、拖动分组框图标实时跟随已实现。Win11 主机外接显示器（主屏 2560×1600@150% + 外接屏 1920×1080@100%）实测通过：双屏启动、跨屏拖动实时跟随、副屏 100% 网格排布与组内排序、副屏断开迁移与恢复、副屏分辨率 1920×1080→1280×720 钳制；期间修复 4 个多屏缺陷（副屏单元格间距按 DPI 换算、系统搬移图标防误删归属、迁移落点避开已有图标、目标屏无图标时按 DPI 换算并校正）。**v1.0.0 已发布（2026-12-21）**：`feature/m5-release` 已合并 `main`，打附注标签 `v1.0.0` 并创建 GitHub Release，附安装包 `DesktopOrganizer-Setup-1.0.0.exe` 与更新说明；切换主显示器、动态缩放比例、锁屏唤醒、UAC 等作为已知未验证环境项记录，留待后续版本补测。M5 评审缺陷（M5-1~M5-4）已修复并通过全部 123 项测试，已合并 `main` 并打附注标签 `v1.0.1`（2026-12-21，版本号升至 1.0.1），已创建 GitHub Release（`DesktopOrganizer-Setup-1.0.1.exe`）。**v1.1.0 已发布（2026-12-21）**：`feature/m6-wallpapers` 已合并 `main`，打附注标签 `v1.1.0` 并创建 GitHub Release（附安装包 `DesktopOrganizer-Setup-1.1.0.exe`）。M6 壁纸扩展（版本号 1.1.0）包含：M6.1 DDW 动态壁纸（导入 `.ddw`、按时段自动选图切换、状态持久化与启动恢复、官方 `IDesktopWallpaper` 设置壁纸）与 M6.2 Wallpaper Engine 本地资源管理（扫描 Steam 创意工坊 431960 并合并本地壁纸库、调用 `wallpaper64.exe -control openWallpaper -file`），已接入主窗口「壁纸」页；统一本地壁纸库目录 `%AppData%\DesktopOrganizer\wallpapers`：`ddw` 支持平铺 `.ddw` / 子文件夹 `.ddw` / 解压后的 `theme.json` 主题文件夹，`wallpaper-engine` 支持每张壁纸一个文件夹（内含 `project.json`），壁纸页提供「打开壁纸文件夹」按钮，用户复制文件后点「重新扫描」即可加载；新增 `Wallpapers.Tests` 25 项，全量 **148 项测试通过**（Core 59 + Desktop 52 + Wallpapers 25 + Widgets 12），构建 0 错误 0 警告；已用真实 DDW 主题（Big Sur #1、Dynamic 7、Peak）与本地 Wallpaper Engine 库 95 个资源实测；M6.3 其他小组件待后续。**v1.1.1 已发布（2026-12-21）**：M6 评审缺陷（M6-1~M6-4）已在 `fix/m6-review-defects` 分支修复并通过全部 150 项测试（新增 2 项），已合并 `main`、打附注标签 `v1.1.1` 并创建 GitHub Release（附安装包 `DesktopOrganizer-Setup-1.1.1.exe`）。详见 [IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) 各里程碑实现记录与 [M2_POC_RESULTS.md](docs/M2_POC_RESULTS.md) 第 11 节。

## 本地数据存储

数据库与运行文件统一放置在 `%AppData%\DesktopOrganizer\`：

```text
%AppData%\DesktopOrganizer\
├── desktop.db        # SQLite 数据库
├── config.json       # 运行时配置
├── logs/             # 日志
├── wallpapers/       # 壁纸库（ddw/ DDW 主题：平铺 .ddw、子文件夹 .ddw 或 theme.json 文件夹；wallpaper-engine/ 本地 Wallpaper Engine 壁纸文件夹；state.json 当前壁纸状态）
└── cache/            # 缓存（含会话标记、wallpapers/ 壁纸提取缓存等）
```

| 数据表 | 用途 | 关键字段 |
| --- | --- | --- |
| `DesktopGroups` | 分组表 | Id、Name、X、Y、Width、Height、MonitorId、BackgroundColor、Opacity、IsCollapsed、IsLocked、SortOrder |
| `DesktopItems` | 桌面项目表 | Id、FilePath、DisplayName、GroupId、SortOrder |
| `Widgets` | 小组件表 | Id、WidgetType、MonitorId、X、Y、Width、Height、IsVisible、IsLocked、SettingsJson |
| `AppSettings` | 通用配置表 | Key、Value（开机启动、主题、语言、显示模式等） |

完整的 DDL、字段约束与 JSON 配置契约见 [接口与数据设计](docs/INTERFACES.md)。

## 开发路线图

第一版严格按 6 个阶段递进，每个里程碑完成并通过验收后才进入下一阶段：

| 阶段 | 里程碑 | 主要内容 | 验收目标 | 状态 |
| --- | --- | --- | --- | --- |
| 阶段一 | M1 项目基础框架 | C# WPF 项目、MVVM 架构、主窗口、系统托盘、单实例、SQLite、后台常驻 | 软件能正常启动、退出、后台运行、保存配置 | 已完成（`m1-base-framework`） |
| 阶段二 | M2 Windows 桌面集成（最高优先级） | 获取桌面文件 / 图标位置、分组显示层、拖拽、归属判断、Explorer 重启恢复、多显示器与 DPI | 真正能够在 Windows 桌面上创建分组，并正常管理真实桌面文件 | 已完成（`m2-desktop-integration`）；M2.1–M2.6 自测 51 项测试通过；多显示器 / Win10 真机验证作为环境限制项经用户确认接受，留待 M5 兼容性阶段 |
| 阶段三 | M3 桌面管理功能 | 分组增删改、大小位置、拖拽归类、排序、自动分类、透明度与颜色、一键隐藏显示 | 能够完成日常桌面整理工作 | 已完成（`m3-desktop-management`）；M3.1–M3.9 与评审缺陷修复后自测 91 项测试通过 |
| 阶段四 | M4 小组件功能 | 数字时钟、模拟时钟、桌面日历、组件管理中心、布局保存恢复 | 时钟和日历可以独立运行，并且可以自由摆放在桌面上 | 已完成（`m4-widgets`）；M4.1–M4.8 真机验收通过，`Widgets.Tests` 12 项通过 |
| 阶段五 | M5 完善和发布 | 开机启动、多显示器适配、异常恢复、低资源占用、Win10/11 兼容、安装包与卸载 | 可以作为正常的 Windows 桌面软件长期使用 | 已完成并发布 `v1.0.0`（2026-12-21）；安装包已编译并通过本机单屏及 Win10 虚拟机安装 / 启动 / 卸载实测；自动整理面板扩展、虚拟图标（回收站）参与整理 / 随分组移动、拖动分组框图标实时跟随已实现；Win11 主机外接显示器双屏启动、跨屏拖动、副屏不同 DPI 网格、副屏断开迁移与恢复、分辨率钳制均实测通过（修复 4 个多屏缺陷）；M5 评审缺陷 M5-1~M5-4 已修复并合并 `main`、打标签 `v1.0.1`（123 项测试通过）；切换主显示器、动态缩放、锁屏唤醒、UAC 等作为已知未验证环境项记录 |
| 阶段六 | M6 壁纸扩展（v1.1.0） | DDW 动态壁纸、Wallpaper Engine 资源管理、其他小组件 | 在不破坏已有功能的情况下扩展新模块 | 已完成并发布 `v1.1.0`（2026-12-21）：M6.1 DDW 动态壁纸、M6.2 Wallpaper Engine 本地资源管理已完成并实测（统一本地壁纸库目录 + 打开文件夹按钮，真实 DDW 主题 + 95 个本地创意工坊资源，全量 148 项测试通过）；已合并 `main`、打附注标签 `v1.1.0` 并创建 GitHub Release（`DesktopOrganizer-Setup-1.1.0.exe`）；M6 评审缺陷 M6-1~M6-4 已修复并合并 `main`、打附注标签 `v1.1.1` 并创建 GitHub Release（150 项测试通过，`DesktopOrganizer-Setup-1.1.1.exe`）；M6.3 其他小组件待后续 |

每个里程碑的任务拆分、详细步骤与验收清单见 [实现方案与里程碑计划](docs/IMPLEMENTATION_PLAN.md)。

## 文档导航

| 文档 | 内容 |
| --- | --- |
| [README.md](README.md) | 项目总览、范围、技术栈、路线图、Git 协作规范（本文件） |
| [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) | 详细实现步骤、里程碑任务拆分、技术验证门禁、验收标准、风险与待确认事项 |
| [docs/INTERFACES.md](docs/INTERFACES.md) | 模块边界、数据模型、数据库 DDL、核心接口定义、关键规则与 JSON 契约 |
| [docs/M1_REVIEW.md](docs/M1_REVIEW.md) | M1 独立评审记录（完成度核查、进入 M2 前置项、执行建议与结论） |
| [docs/M2_POC_RESULTS.md](docs/M2_POC_RESULTS.md) | M2.0 底层技术验证结果（POC-1~POC-6 实测、门禁结论与备选方案） |
| [桌面整理开发.pdf](桌面整理开发.pdf) | 原始设计对话（需求与 ChatGPT 设计方案） |

## 开发环境

- Windows 10 / 11 64 位
- .NET SDK 11.0.101（由根目录 [`global.json`](global.json) 锁定；目标框架为 .NET 10 LTS 的 `net10.0` / `net10.0-windows`，运行需要 .NET 10 运行时 / 桌面运行时）
- Visual Studio 2026（安装「.NET 桌面开发」工作负载）
- Git；如需命令行管理 GitHub，可安装 GitHub CLI（`gh`）

## 开发与 Git 协作规范

> 面向首次使用 Git 的协作者：按下面的约定操作即可，不需要记复杂命令。

### 分支约定

| 分支 | 用途 |
| --- | --- |
| `main` | 稳定分支，始终保证可构建、可运行；只合并已通过验收的代码，不直接做未完成实验 |
| `feature/mX-xxx` | 里程碑或功能开发分支，例如 `feature/m1-foundation`、`feature/m2-desktop-integration` |
| `fix/xxx` | 问题修复分支，例如 `fix/explorer-restart` |
| `docs/xxx` | 纯文档修改分支 |

每个里程碑验收通过、合并回 `main` 后，在 `main` 上打标签（Tag）留档，例如 `m1-base-framework`、`m2-desktop-integration`，最终发布打 `v1.0.0`。

### 日常开发流程

```powershell
# 1. 切到主分支并拉取最新代码
git switch main
git pull

# 2. 为当前里程碑创建独立分支
git switch -c feature/m1-foundation

# 3. 开发并验证（dotnet build 必须 0 错误、0 新增警告）

# 4. 暂存并提交
git add .
git commit -m "feat(app): 搭建 M1 基础框架与主管理窗口"

# 5. 推送到 GitHub
git push -u origin feature/m1-foundation

# 6. 验收通过后合并回 main
git switch main
git merge --no-ff feature/m1-foundation
git push

# 7. 为里程碑打标签
git tag m1-base-framework
git push origin m1-base-framework
```

### 提交信息规范

格式：`<type>(<scope>): <简述>`（采用 Conventional Commits 约定，简述可用中文）

| type | 含义 |
| --- | --- |
| `feat` | 新功能 |
| `fix` | 修复问题 |
| `docs` | 文档变更 |
| `refactor` | 重构（不改变行为） |
| `test` | 测试相关 |
| `chore` | 杂项（依赖、配置、脚本） |
| `build` | 构建与打包 |
| `style` | 代码格式调整 |

示例：

```text
feat(desktop): 实现桌面分组显示层与图标位置同步
fix(widget): 修复日历跨月切换时日期偏移
docs(plan): 补充 M2 技术验证结论
test(core): 补充自动分类规则单元测试
```

### 提交前检查清单

- [ ] `dotnet build DesktopOrganizer.slnx` 零错误、零新增警告
- [ ] 本次改动对应的里程碑验收项已逐项自测通过
- [ ] 未提交 `bin/`、`obj/`、`.vs/`、`*.user` 等构建与本地文件（已在 `.gitignore` 中忽略）
- [ ] 未提交密钥、令牌、个人隐私等敏感内容（本仓库为公开仓库）
- [ ] 文档（README / 实现计划 / 接口设计）与代码保持一致

### 常用命令速查

| 目的 | 命令 |
| --- | --- |
| 查看当前状态 | `git status` |
| 查看改动内容 | `git diff` |
| 查看提交历史 | `git log --oneline --graph` |
| 撤销工作区某个文件的修改 | `git restore <文件路径>` |
| 查看所有分支 | `git branch -a` |
| 切换分支 | `git switch <分支名>` |
| 拉取远程更新 | `git pull` |
| 推送当前分支 | `git push` |
| 查看标签 | `git tag` |
| 查看远程仓库地址 | `git remote -v` |
