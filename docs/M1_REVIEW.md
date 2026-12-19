# Desktop Organizer M1 评审记录

> 依据：仓库根目录 [`桌面整理开发.pdf`](../桌面整理开发.pdf)、[README.md](../README.md)、[实现方案与里程碑计划](IMPLEMENTATION_PLAN.md)、[接口与数据设计](INTERFACES.md)
> 评审对象：分支 `feature/m1-foundation`（提交 `52429ed`）
> 文档状态：评审完成，结论为「补齐前置项后进入 M2.0」
> 更新日期：2026-12-19

## 1. 评审目的与范围

M1 已由开发方自测并标记为「待验收」。本文记录一次独立评审的结论，回答两个问题：

1. M1 的实际完成度是否达到 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 中 M1 验收清单的要求？
2. 下一步应当**继续优化 M1**，还是**进入 M2 开发**？

评审范围覆盖：全部 6 个源码工程与 3 个测试工程的源码、数据库 DDL、配置文件契约、Git 分支状态，以及本地构建与测试的实际执行结果。**不包含**界面视觉的主观评价（以开发方自测截图记录为准）。

## 2. 评审方法

| 环节 | 方式 |
| --- | --- |
| 需求基线 | 通读 PDF 原方案 16 页（含 5 项底层技术验证要求、6 个开发阶段、3 条重要建议） |
| 设计基线 | 通读 `IMPLEMENTATION_PLAN.md`、`INTERFACES.md`，提取 M1 验收清单与接口契约 |
| 代码审查 | 逐文件阅读 `src/` 下 88 个 `.cs` 与 8 个 `.xaml` 源文件 |
| 构建验证 | 执行 `dotnet build DesktopOrganizer.slnx` |
| 测试验证 | 执行 `dotnet test DesktopOrganizer.slnx` |
| 仓库状态 | `git log` / `git ls-files` / `git branch` / `git tag` 核查分支与跟踪文件 |

评审环境：Windows，.NET SDK **11.0.101**，已安装运行时 `Microsoft.WindowsDesktop.App 10.0.16`。

## 3. 结论摘要

**M1 质量达标，不建议继续优化；应补齐 5 项前置工作后直接进入 M2.0 技术验证。**

- M1 的实现质量符合设计契约：构建 0 错误 0 警告，20 个单元测试全部通过，分层隔离严格遵守 [INTERFACES.md 第 1 节](INTERFACES.md#1-模块依赖与职责边界) 的依赖规则。**这是一个合格的 M1，不需要返工。**
- 继续打磨 M1 的边际收益接近零，而项目 90% 的技术风险集中在 M2.0。PDF 原方案第 3.2 节明确要求「先做原生桌面集成验证，再确定最终方案」，第 11 节第一条建议即「不要低估桌面整理功能的难度」。**在门禁验证之前优化基础设施属于错误排序**——若 POC 失败需切换方案 B，`DesktopItems` 表语义、图标网格排布与面板宿主都要重新评估，当前打磨的成果可能失效。
- 但 M1 存在 **5 项必须在进入 M2 前补齐的缺口**（第 5 节），其中 2 项是桌面层安全网的前置条件，1 项是流程收尾，2 项是协作与仓库卫生。这 5 项合计约半天工作量，**它们不是「优化」，而是「M2 的必要前置」**。

## 4. M1 完成度核查

### 4.1 构建与测试（评审方实测）

| 项目 | 结果 |
| --- | --- |
| `dotnet build DesktopOrganizer.slnx` | **0 错误、0 警告**（9 个工程全部成功） |
| `dotnet test` — `Core.Tests` | **20 个测试全部通过**，耗时 200 ms |
| `dotnet test` — `Desktop.Tests` | ⚠️ 输出「没有可用测试」（工程内无测试类） |
| `dotnet test` — `Widgets.Tests` | ⚠️ 输出「没有可用测试」（工程内无测试类） |
| 构建产物中是否混入 Git 跟踪 | 否，`git ls-files` 中无 `bin/` / `obj/` 文件 |

> `Desktop.Tests` 与 `Widgets.Tests` 是按 [IMPLEMENTATION_PLAN.md 第 3 节](IMPLEMENTATION_PLAN.md#3-目标工程结构) 预先建立的空工程，M2 / M4 才开始填充。此处**不算缺陷**，但 `dotnet test` 的「没有可用测试」输出容易被 CI 误判为失败，需注意（第 6.4 节）。

### 4.2 验收清单逐项核查

| M1 验收项 | 状态 | 依据 |
| --- | --- | --- |
| 6 源码工程 + 3 测试工程 | ✅ | `DesktopOrganizer.slnx` 与 `INTERFACES.md` 第 1 节依赖表完全一致 |
| SQLite 4 表 + `user_version = 1` | ✅ | `SqliteDatabaseInitializer.SchemaSql` 与文档 DDL 逐字一致；`user_version` 高于程序版本时拒绝启动 |
| 外键约束生效 | ✅ | `SqliteConnectionFactory` 每个连接执行 `PRAGMA foreign_keys = ON`；级联删除有测试覆盖 |
| 路径大小写唯一 | ✅ | `FilePath TEXT NOT NULL COLLATE NOCASE UNIQUE`；测试验证重复路径抛异常 |
| 配置缺失 / 损坏回退 | ✅ | 损坏文件备份到 `cache/` 后回退默认值；`LastLoadWarning` 传递到日志 |
| 托盘 7 项菜单与顺序 | ✅ | 见 4.3 节说明 |
| 关闭窗口 = 隐藏不退出 | ✅ | `ShutdownMode="OnExplicitShutdown"` + `OnMainWindowClosing` 取消并 `Hide()` |
| 单实例 + 激活 | ✅ | `MutexSingleInstanceService`：命名互斥量判重 + 命名管道激活，10 次 × 400 ms 退避重试 |
| 窗口位置持久化 | ✅ | `config.json` 保存 `MainWindow` 位置 / 大小 / 最大化状态；越界位置不恢复 |
| 单元测试覆盖 | ✅ | 数据库初始化、仓储 CRUD / 级联 / 大小写、`AppSettings` 非法值回退、`config.json` 损坏回退、文件日志 |

### 4.3 关于托盘菜单文案

PDF 原方案第 2.3 节的托盘右键菜单结构为：

```text
桌面管理工具          ← 分组标签行，非可点击菜单项
────────────
打开管理中心
显示全部桌面组件
隐藏全部桌面组件
锁定桌面布局
────────────
设置
检查更新
退出软件
```

代码实现的 7 个可点击菜单项（`ShellTrayService`）与原方案**完全一致**，含两条分隔线。当前实现未渲染「桌面管理工具」这一标签行——这是可接受的视觉差异，不影响功能与事件契约，**不作为缺陷记录**。

### 4.4 分层隔离核查

`INTERFACES.md` 第 1 节要求 `Core` 不引用 WPF / Win32 / COM / SQLite。实测：

- `DesktopOrganizer.Core.csproj` 目标框架 `net10.0`，无任何 `PackageReference`，仅含 `Models/`、`Interfaces/`、`Services/` 三个纯 C# 目录。✅
- Win32 P/Invoke 全部集中在 `Infrastructure/Windows/`（`TrayNativeMethods`、`ShellTrayService`）与 `Infrastructure/Database/`（SQLite）。✅
- `DesktopOrganizer.Desktop`、`DesktopOrganizer.Widgets` 仅有目录骨架（`.gitkeep`），未提前塞入实现。✅
- `DesktopOrganizer.Wallpapers` 仅含 `IWallpaperProvider` 与 `NullWallpaperProvider`，未在 `App` 中注册。✅

**结论：分层隔离执行严格，为 M2 可能切换方案 B 保留了完整可能。**

### 4.5 流程状态

| 项目 | 状态 |
| --- | --- |
| M1 代码所在分支 | `feature/m1-foundation`（1 个提交 `52429ed`） |
| 是否已合并 `main` | ❌ 否。`main` 上仅 12 个文件，`feature/m1-foundation` 上 106 个 |
| 是否已打标签 | ❌ 否。仓库无任何 tag，缺少 `m1-base-framework` |
| 远程推送 | ✅ `origin/feature/m1-foundation` 已存在 |
| 工作区 | 干净（`git status` 无输出） |

## 5. 进入 M2 前必须补齐的前置项

以下 5 项**不是 M1 的优化项，而是 M2 的必要前置**。M2 一旦开始操作真实桌面图标，缺少第 1、2 项等于拿用户桌面做赌注。

| 优先级 | 编号 | 事项 | 理由 | 预估 |
| --- | --- | --- | --- | --- |
| 1 | P-1 | **全局异常捕获**：注册 `DispatcherUnhandledException`、`AppDomain.UnhandledException`、`TaskScheduler.UnobservedTaskException` | [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 将其排在 M5.3，但 M2 起风险等级跃升。必须能「写日志 → 尽力恢复原生桌面可见状态 → 释放单实例锁 → 退出」。当前 `App.xaml.cs` 无任何全局异常处理 | 2 h |
| 2 | P-2 | **`session.lock` 会话标记**：按 [INTERFACES.md 6.8 节](INTERFACES.md#68-布局保存恢复与异常会话) 实现启动创建、正常退出删除、残留检测 | 同上，是异常退出检测的前提。M2 拖拽 / 折叠过程中进程被强杀时，需要有对账依据。全仓库当前无 `session.lock` 相关实现 | 2 h |
| 3 | P-3 | **合并 `feature/m1-foundation` → `main` 并打标签 `m1-base-framework`** | 否则 M2 分支基线混乱，方案 A / B 切换时缺少可回滚锚点 | 0.5 h |
| 4 | P-4 | **添加 `global.json` 锁定 SDK 版本** | 评审环境实际为 **SDK 11.0.101** 编译 `net10.0`，而 README「开发环境」写的是「.NET 10 SDK」。仓库无 `global.json`，也无 `Directory.Build.props`。多人协作时不同 SDK 行为可能不一致 | 0.5 h |
| 5 | P-5 | **`.screenshots/` 加入 `.gitignore`** | 该目录已存在（含 `.tmp` 子目录）但为空，未被忽略，存在误提交风险 | 5 min |

> P-1 与 P-2 建议在 M2.0 POC 之前完成，而非等到 M2 正式开发。POC 阶段若能在真实桌面上移动图标，就已经具备破坏用户桌面状态的能力。

## 6. M2 过程中应顺手修正的实现偏差

以下问题**不阻塞 M2 启动**，但应在 M2 开发期间一并处理，避免技术债累积。

| 编号 | 问题 | 位置 | 说明 |
| --- | --- | --- | --- |
| I-1 | `AppSettingsService.SaveAsync` 未使用事务 | `Core/Services/AppSettingsService.cs` | 7 个配置键分 7 次独立写入，中途崩溃会留下部分写入的脏状态。违反 [INTERFACES.md 4.2 节](INTERFACES.md#42-sqlite-初始化约定)「所有多行写入必须在事务中完成」 |
| I-2 | 每次数据操作新建连接 | `Infrastructure/Database/SqliteConnectionFactory.cs` | `SaveAsync` 一次保存触发 7 次连接开闭。M2 高频写库（拖拽、排序）时需改为连接复用或批量事务 |
| I-3 | 日志级别配置与接口能力脱节 | `Core/Interfaces/IAppLogger.cs` | 接口仅暴露 `Info` / `Warn` / `Error`，但 `FileLogger.ParseLevel` 支持 `Trace` / `Debug` / `Critical`。将 `config.json` 的 `logLevel` 设为 `Debug` 不会产生任何额外输出 |
| I-4 | 空测试工程导致 CI 噪音 | `tests/Desktop.Tests`、`tests/Widgets.Tests` | `dotnet test` 输出「没有可用测试」，易被误判为失败。M2 开始填充测试后自然消除；若需长期保留空工程，可考虑暂从解决方案移除 |

## 7. 遗留观察（记录但不建议处理）

| 编号 | 观察 | 现状判断 |
| --- | --- | --- |
| N-1 | 托盘未处理 `WM_LBUTTONDBLCLK` | 文档写「左键单击 / 双击托盘图标」，当前仅处理 `WM_LBUTTONUP`，双击会触发两次打开。实际体验无明显问题 |
| N-2 | `NotifyExistingInstance` 重试失败后静默返回 | 10 次重试全部失败时无日志、无用户提示，第二个进程直接退出。极端场景下用户会困惑 |
| N-3 | 托盘图标使用系统默认图标 | 开发方已记录为已知说明，M5 制作安装包时替换 |
| N-4 | `FileLogger` 每条日志执行 `File.AppendAllText` + `Directory.CreateDirectory` | 低频日志下可接受；M5 性能验收（D-10，空闲 CPU ≤ 1%）时再评估 |

## 8. M2.0 技术验证的执行建议

以下建议基于 PDF 原方案第 3.2 节的 5 项验证要求，以及 `IMPLEMENTATION_PLAN.md` M2.0 节的门禁定义。

1. **先在 `ShellIntegration/` 写最小原型，不碰业务层。** POC 代码是一次性的，不要提前抽象。业务层接口（`IDesktopIconHost`、`IDesktopGroupPanelHost`）保持现有形态即可。
2. **优先做 POC-2（面板层级）。** 把 WPF 窗口挂到 `Progman` / `WorkerW` 之间并保证内容区点击穿透，在 Windows 11 上有已知难点。这一项不通过，其余 4 项无需测试。
3. **POC-1 / POC-3 优先使用 `IFolderView2` 而非 `IFolderView`。** 位置读写接口更完整，可减少 `SelectAndPositionItems` 的反复试探。
4. **POC-6 必须在 POC 阶段给出结论。** 方案 A 下「隐藏组内原生图标」没有干净方案，很可能退化为「把图标移到屏幕外」或「折叠时图标临时移出分组区域」。该结论直接影响 `DesktopItems` 的语义与 D-9 决策，不能拖到 M3。
5. **POC 结论必须落文档。** 当前 [IMPLEMENTATION_PLAN.md 第 8 节](IMPLEMENTATION_PLAN.md#8-待确认的实现级决策) 的 D-9（隐藏分组时图标处理）状态为「待确认（M2 POC 结论后）」，说明该决策已被正确阻塞。
6. **同步补写纯函数单元测试。** M2 中的 `GroupHitTester`、`GroupIconGridLayout`、坐标归一化换算是整个里程碑最容易出现隐蔽 bug 的部分，且**恰好可以完全脱离真实桌面测试**。建议在写 POC 的同时就把 `tests/Desktop.Tests` 填上，不要等到 M2.6。

## 9. 后续动作跟踪

> 2026-12-19 更新：P-1 ~ P-5、I-1 ~ I-3 已在合并 `main` 前完成并有单元测试/运行自测覆盖；I-4 与 M2.0 在 M2 分支处理。

| 编号 | 动作 | 负责阶段 | 状态 |
| --- | --- | --- | --- |
| P-1 | 全局异常捕获 | M2.0 前 | 已完成（`App.xaml.cs` 三个全局异常处理器 + 致命异常统一处理，保留 `session.lock`） |
| P-2 | `session.lock` 会话标记 | M2.0 前 | 已完成（`FileSessionMarkerService`，单元测试 + 强制结束进程自测通过） |
| P-3 | 合并 `main` + 打标签 `m1-base-framework` | M2.0 前 | 已完成（合并提交并推送标签） |
| P-4 | 添加 `global.json` | M2.0 前 | 已完成（锁定 SDK 11.0.101，`rollForward: latestFeature`） |
| P-5 | `.screenshots/` 加入 `.gitignore` | M2.0 前 | 已完成（同时忽略 `.workbuddy/`） |
| I-1 | `SaveAsync` 改事务 | M2 期间 | 已完成（`IAppSettingsRepository.SetManyAsync` 单事务批量写入） |
| I-2 | 数据库连接复用 | M2 期间 | 已完成（显式启用连接池 + 批量写入共享连接与事务） |
| I-3 | `IAppLogger` 补 Debug / Trace | M2 期间 | 已完成（`Trace` / `Debug` 补齐，`critical` 映射修正） |
| I-4 | 填充 `Desktop.Tests` | M2 期间 | 已完成（`GroupHitTester` / `GroupIconGridLayout` / 坐标换算 13 个测试通过） |
| — | M2.0 五项 POC 验证并记录结论 | M2.0 | 已执行：POC-1/POC-3 通过、POC-2 未通过，阻塞待决策，见 [M2_POC_RESULTS.md](M2_POC_RESULTS.md) |

## 10. 评审结论

**建议：补齐第 5 节的 5 项前置工作后，直接进入 M2.0 技术验证，不建议在 M1 上继续投入。**

理由重申：M1 的实现质量已达到验收标准，继续打磨的收益接近零；而 M2.0 是方案 A / 方案 B 的生死门，**在最高风险项被验证之前优化低风险代码，是典型的错误排序**。

同时需要明确：本结论**不构成 M1 的正式验收通过**。[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M1 验收清单中的人工验证项（首次启动目录创建、窗口显示、关闭隐藏、单实例唤起、配置持久化、托盘退出、日志记录）依赖开发方的运行自测记录，评审方仅核实了构建、测试与代码实现，**未执行桌面端人工验收**。建议在 P-3 合并 `main` 之前，由验收方按清单逐项过一遍并勾选。
