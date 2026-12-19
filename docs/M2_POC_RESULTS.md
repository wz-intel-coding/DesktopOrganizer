# Desktop Organizer M2.0 底层技术验证（POC）结果

> 依据：[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M2.0 门禁、[M1_REVIEW.md](M1_REVIEW.md) 第 8 节执行建议、[`桌面整理开发.pdf`](../桌面整理开发.pdf) 第 3.2 节
> 分支：`feature/m2-desktop-integration`
> 日期：2026-12-19（初版）；2026-12-19 补充外部核实与方案评估（见第 10 节）
> 结论：**POC-2 未通过（严格定义），触发门禁停止条件；不进入 M2.1 正式开发，等待方案决策**
> 2026-12-19 更新：已确认采用**方案 A′（D-11）**，定向验证全部通过，M2.1 / M2.2 核心桌面层已实现并实测，详见第 11 节。

## 1. 验证环境与方法

| 项目 | 内容 |
| --- | --- |
| 操作系统 | Windows 11 **26H2**（Build 26300.10253） |
| 显示器 | 单显示器 2560×1600，系统缩放 150%（物理像素坐标） |
| 运行时 | .NET SDK 11.0.101，`Microsoft.WindowsDesktop.App 10.0.16` |
| 桌面图标 | 68 个真实桌面项目 + 1 个测试文件夹 `DesktopOrganizer_PocTest` |
| 原型位置 | `src/DesktopOrganizer.Desktop/ShellIntegration/ShellInterop.cs`（Shell COM / Win32 互操作定义） |
| 验证方式 | 临时 WPF/Win32 验证程序（不提交仓库）调用原型代码；桌面截图与返回值日志对照；全部操作后恢复原状 |

> **版本性质更正（2026-12-19 补充）**：初版将 26H2 记为「Insider/预览分支」，**该描述不准确**。按微软官方发布信息，Windows 11 26H2（Build 26300）已于 **2026-09-29 作为正式发布频道（GA）上市**，家用版 / 专业版支持至 2028-10-10，属当前主流正式版本。
>
> 本机 Build 26300.10253 高于微软「2026-12 B」公布的 26300.10248，可能是更新的累积更新或预览累积更新，**不影响结论**：即使回退到 26H2 正式版，WorkerW / Progman 层级结构也不会变化（见第 10.1 节的第三方实测）。
>
> 这一更正是重要的：它意味着 **26H2 不是可以回避的边缘环境，而是产品必须支持的目标环境**（详见第 10.2 节）。

> 说明：当前开发机只有 Windows 11 26H2 单一环境，无法执行 Windows 10 / Windows 11 23H2、24H2 的对照验证，也无法验证多显示器与分辨率切换。测试用文件夹已删除，测试中临时设置的 `FWF_TRANSPARENT` 标记已清除（`0x40200324` → `0x40200224`）。

## 2. 五项验证结果总览

| 编号 | 验证项 | 结果 | 摘要 |
| --- | --- | --- | --- |
| POC-1 | 获取桌面图标、名称和图标位置 | **通过** | `IShellWindows` → `IServiceProvider` → `IShellBrowser` → `IFolderView2` / `IShellItem` 链路可用，69 个图标均可枚举 |
| POC-2 | 将分组面板显示在桌面图标后方 | **未通过** | 标准 Shell 接口下无法在原生图标后方绘制可见面板；仅能在图标上方渲染，且无法与下方图标做半透明混合 |
| POC-3 | 拖动图标后判断归属 | **通过（移动能力）** | `IFolderView2.SelectAndPositionItems` 可移动原生图标并读取新位置；图标会吸附到系统网格并在桌面范围内钳制 |
| POC-4 | Explorer 重启后恢复分组与图标状态 | **未执行** | 被 POC-2 门禁阻断（按计划不继续消耗验证） |
| POC-5 | 多显示器 / 不同 DPI / 分辨率变化 | **部分验证** | 仅验证单显示器 150% DPI 下坐标为物理像素；多显示器与分辨率变化未验证 |
| POC-6 | 折叠 / 隐藏组内图标的可行性 | **不可行** | 图标移出屏幕会被钳制回可见桌面网格，无单图标隐藏接口 |

## 3. POC-1：桌面图标枚举（通过）

调用链：

```text
CLSID_ShellWindows (IShellWindows)
  → FindWindowSW(SWC_DESKTOP, SWFO_NEEDDISPATCH)
  → IOleServiceProvider.QueryService(SID_STopLevelBrowser, IShellBrowser)
  → IShellBrowser.QueryActiveShellView()
  → IFolderView2（独立完整 vtable 定义，不能用 C# 接口继承声明）
  → IFolderView2.GetItem(i, IID_IShellItem) / Item(i) / GetItemPosition(pidl)
```

实测数据：

- `ItemCount(SVGIO_ALLVIEW)` = **68**（创建测试文件夹后为 69）。
- 每个图标可取得：
  - 显示名（`SIGDN_NORMALDISPLAY`）：如「此电脑」「回收站」「控制面板」等；
  - 文件系统路径（`SIGDN_FILESYSPATH`）：文件 / 文件夹 / 快捷方式正常；系统虚拟项返回 `0x80070057`（与 D-3 约定一致，`FilePath = null`）；
  - 是否文件夹（`SFGAO_FOLDER`）；
  - 位置 `GetItemPosition`：物理像素，示例 `(35, 2)`、`(35, 119)`、`(35, 236)`。
- 视图参数：
  - `GetSpacing` = **115 × 117**（物理像素，150% DPI）；
  - `GetAutoArrange` 返回 `S_FALSE`（自动排列关闭）；
  - `GetCurrentFolderFlags` = `0x40200224`（含 `FWF_DESKTOP`、`FWF_SNAPTOGRID`，**不含** `FWF_TRANSPARENT`）；
  - 网格原点 `(35, 2)`，单元格 115×117。
- 关键实现注意：`IFolderView2` 必须作为独立 `[ComImport]` 接口按 vtable 顺序重述 `IFolderView` 全部 14 个基接口方法；使用 C# `interface IFolderView2 : IFolderView` 继承时，调用 `GetItem` 等派生方法会抛出 `InvalidCastException`。`IShellWindows` 亦需按 `IDispatch + IShellWindows` 完整 vtable 声明，动态 `dynamic` 调用 `FindWindowSW` 会因 `VARIANT*` 参数绑定失败（`TargetParameterCountException`）。

## 4. POC-2：分组面板层级（未通过，门禁项）

在 Windows 11 26H2（Build 26300）上逐一验证了以下挂载方式（均使用 `SetParent` / `HwndSource.ParentWindow`，并用隐藏其它窗口的方式截取真实桌面）：

| 方案 | 挂载位置 | 结果 |
| --- | --- | --- |
| A | `Progman` 子窗口（图标视图上方或下方） | **不可见**。窗口存在、可见、`WM_PAINT` 正常投递且 Z 序位于 `SHELLDLL_DefView` 之上，但屏幕不显示任何内容（纯 Win32、标准 Button、WPF `HwndSource` 均一致） |
| B | `Progman` 下的 `WorkerW` 子窗口（尝试经典的“图标后方 WorkerW”方案） | **不可见**。已发送 `0x052C`（含 `wParam=0xD` 等变体）未产生新的顶层 WorkerW；现有 WorkerW 是 `Progman` 子窗口，其子窗口不可见 |
| C | `SHELLDLL_DefView` 子窗口、置于 `SysListView32` **上方** | **可见**。纯 Win32 按钮与 WPF `HwndSource` 均正常渲染在桌面图标上方（遮挡图标） |
| D | `SHELLDLL_DefView` 子窗口、置于 `SysListView32` **下方**（期望位于图标后方） | **不可见**。Z 序确认位于 `SysListView32` 之后，但 `SysListView32`（FolderView）绘制不透明桌面背景，把下方窗口完全盖住 |
| E | 在方案 D 基础上调用 `IFolderView2.SetCurrentFolderFlags(FWF_TRANSPARENT, FWF_TRANSPARENT)` | Flag 设置成功（`0x40200224` → `0x40200324`），但**无透明效果**，面板仍被图标视图盖住 |
| F | 方案 C 改用 `UsesPerPixelOpacity=true` 的 WPF `HwndSource` 子窗口（半透明背景） | 面板可渲染，但**不与下方桌面图标做 alpha 混合**（`alpha=70` 仍渲染为不透明深色块），无法实现“透出图标”的半透明背景 |

结论：

- 当前环境下**无法使用标准 Shell 接口把分组背景面板画在原生桌面图标后方**，因此不满足 M2.0 对 POC-2 的通过标准（“面板位于壁纸之上、原生图标之下；内容区不拦截图标操作”）。
- 按 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M2.0 门禁规定：“任一项在目标 Windows 版本上无法稳定通过 → 停止开发并上报，评估是否按原方案切换为方案 B，经用户确认后修订计划；不得使用未经验证的脆弱消息机制绕过。”
- 未尝试的脆弱绕过手段（如 `LVM_*` 消息修改桌面 ListView、未公开的 DirectComposition 注入等）按原方案要求**不采用**。

## 5. POC-3：图标移动与位置读取（通过）

使用 `IFolderView2.SelectAndPositionItems(1, [pidl], [point], SVSI_POSITIONITEM | SVSI_NOTAKEFOCUS)` 对测试文件夹图标 `DesktopOrganizer_PocTest` 实测：

| 操作 | 目标坐标 | 返回 | 读取到的新位置 |
| --- | --- | --- | --- |
| 初始位置 | — | — | `(35, 1406)` |
| 移动到 `(900, 400)` | `(900, 400)` | `S_OK (0x00000000)` | `(955, 353)`（吸附到系统网格：列 8 × 115 + 35，行 3 × 117 + 2） |
| 尝试移出屏幕 | `(3000, 1800)` | `S_OK (0x00000000)` | `(2450, 1406)`（钳制到桌面可见网格最后一列 / 最后一行） |
| 恢复原位 | `(35, 1406)` | `S_OK (0x00000000)` | `(35, 1406)`（完全恢复） |

结论与影响：

- 通过现代 Shell 接口移动原生图标**可行**，不需要 `SysListView32 + LVM_*`。
- 系统开启 `FWF_SNAPTOGRID`：位置会被吸附到原生网格（150% DPI 下为 115×117 物理像素）；客户端自绘分组网格与图标定位必须与原生网格对齐（或评估 `FWF_SNAPTOGRID` 的行为）。
- 图标位置会被钳制在可见桌面范围内，无法通过移出屏幕实现隐藏。

## 6. POC-6：折叠 / 隐藏组内图标（不可行）

- 单图标隐藏：`IFolderView` / `IFolderView2` 无“隐藏指定项”接口；将图标移动到屏幕外会被钳制回可见网格（见 POC-3），因此**方案 A 下无法干净地隐藏单个折叠分组的图标**。
- 全局隐藏：`FWF_NOICONS` 可隐藏全部桌面图标（影响未分组图标，不适合作为分组折叠方案；本次未单独验证视觉效果）。
- 影响：原 [INTERFACES.md](INTERFACES.md) 6.2「折叠分组只显示标题栏、组内图标隐藏」与 D-9 的“折叠 / 隐藏时图标处理”在方案 A（当前环境）下无法按原假设实现，必须随最终方案重新设计。

## 7. POC-4 / POC-5 状态

- **POC-4（Explorer 重启恢复）**：未执行。按 M2.0 门禁，POC-2 未通过时不再继续消耗验证；同时 `IFolderView2` / `IShellWindows` 对象与 Explorer 生命周期强绑定，重启后需重新获取视图并重挂面板，在 POC-2 方案确定前测试无意义。
- **POC-5（多显示器 / DPI / 分辨率）**：仅确认在 150% DPI 单显示器环境下 Shell 返回物理像素坐标；多显示器、不同 DPI 组合、分辨率变化及 Windows 10 均未验证。

## 8. 门禁结论与可选方案

**门禁结论：M2.0 未通过。** 不进入 M2.1–M2.7 正式开发。以下方案需要决策后修订 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 再继续：

| 方案 | 说明 | 优点 | 缺点 / 风险 |
| --- | --- | --- | --- |
| **方案 B：自建桌面显示层**（原方案备选） | 隐藏原生桌面图标（`FWF_NOICONS` 或等价机制），由软件自行渲染图标层、分组背景、折叠与隐藏 | 完全掌控分组视觉、折叠隐藏、排序；不受系统图标视图不透明限制 | 工作量大：需自行实现图标绘制（Shell 图标提取）、双击 / 右键系统菜单（Shell 上下文菜单）、重命名、删除到回收站、打开位置、拖拽等；**风险等级高**：`FWF_NOICONS` 隐藏全部图标后，未分组图标也由软件绘制，软件崩溃时用户桌面图标全部消失 |
| **方案 A′：原生图标 + 上方镂空覆盖层** | 保留原生图标与交互；面板改为在 `SHELLDLL_DefView` 上方显示标题栏 / 边框（内容区不绘制背景或仅绘制不遮挡图标的外框），分组背景透明度只能作用于标题栏 / 边框或改为「区域高亮」 | 保留原生文件操作，实现成本最低；**最坏情况仅覆盖层未绘制，原生桌面完好无损** | 无法实现原方案「图标后方的半透明分组背景面板」（**注：该限制为 24H2+ 平台约束，非本方案独有，见第 10.3 节**）；折叠隐藏组内图标仍无干净方式（需按第 10.4 节重新定义语义） |
| **方案 A-兼容性复测** | 在目标 Windows 10 / Windows 11 23H2、24H2 真机上复测 `Progman / WorkerW` 与 `SHELLDLL_DefView` 层级 | 若这些系统上 WorkerW 方案可用，可继续方案 A | **战略价值低**：23H2 / 24H2 均已停止支持（见第 10.2 节），复测对象为正在被淘汰的系统；且 26H2 为当前主流正式版，无法回避 |

初版建议：

1. 若产品目标系统**包含 Windows 11 26H2 及后续版本**，建议评估**方案 B**（或明确降级视觉需求采用方案 A′）；
2. 若用户群主要在 Windows 10 / 11 23H2–24H2，建议先在对应真机复测 POC-2，再决定是否保留方案 A；
3. 无论选择哪种方案，`POC-1`、`POC-3` 的 Shell 接口经验与本次补齐的纯规则单元测试均可复用。

> **以上建议已被第 10 节的外部核实修正。** 第 2 条的前提（目标用户主要是 23H2–24H2）经核实不成立，建议改为第 10.5 节的评估结论。

## 9. 本次同时完成的代码与测试

- `src/DesktopOrganizer.Desktop/ShellIntegration/ShellInterop.cs`：`IShellWindows`、`IOleServiceProvider`、`IShellBrowser`、`IFolderView`、`IFolderView2`、`IShellItem` COM 定义与桌面 Win32 P/Invoke（M2.0 原型，作为后续实现基础）。
- `src/DesktopOrganizer.Core/Services/`（纯规则，方案 A / B 均复用）：
  - `GroupGridMetrics.cs`（布局常量）；
  - `GroupHitTester.cs`（图标中心点命中判定、内容区、折叠排除、Z 序）；
  - `GroupIconGridLayout.cs`（列数、网格坐标、按位置排序）；
  - `DesktopCoordinateConverter.cs`（虚拟桌面 ↔ 显示器相对坐标换算）。
- `tests/Desktop.Tests/`：上述纯规则 13 个单元测试，全部通过（`Core.Tests` 26 个 + `Desktop.Tests` 13 个，共 39 个测试通过，构建 0 警告 0 错误）。

## 10. 外部核实与方案评估（2026-12-19 补充）

本节为 POC 执行后补充的外部信息核实，用于修正第 1 节版本性质、第 8 节方案评估中的偏差。

### 10.1 POC 结论的第三方印证

`GuoJikun/desktop-wallpaper` 项目在 Windows 11 26H2（Build 26300）上做过同类探测，结论与本次 POC 逐条吻合：

| 挂载策略 | 该项目实测 | 本次 POC |
| --- | --- | --- |
| `Progman` 子窗口（`SHELLDLL_DefView` 之下） | 已证否，测试色覆盖率 **0%** | 方案 A 不可见（第 4 节） |
| `WorkerW` 子窗口 | `0x052C`（`wParam=0` 与 `0xD`）**均返回 0**，不产生宿主窗口 | 方案 B 不可见（第 4 节） |
| `Progman` 子窗口（`SHELLDLL_DefView` 之上） | 可见（93.6%），但盖住所有图标 | 方案 C 可见（第 4 节） |

该项目结论为「**26H2 上『壁纸可见』与『图标可见』的分界线就是 `SHELLDLL_DefView`；`Progman` 的子窗口只能落在分界线的某一侧**」，与本次 POC 方案 D 的观察一致。

**结论：POC-2 的失败判断可靠，不是验证不充分。** 同环境下的独立第三方实测得出相同结果。

> 需注意：该第三方项目的**策略 E**（把 `SHELLDLL_DefView` 反向挂成自己的子窗口）实测可达 99.1% 铺满 + 图标正常 + 右键 / 单击 / 双击正常。但该策略要求宿主进程在 Explorer 重启后必须重启（进程内无法自愈，实测 0%），且销毁宿主窗前必须先 `SetParent(DefView → Progman)`，否则会带走图标层。**该策略属于对桌面壳层的反向写操作，风险显著高于本次 POC 尝试的只读 + 挂载方式**，与 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 第 2 节「不移动、不破坏用户文件」「软件异常退出不得破坏 Windows 原生桌面」的约束存在冲突，**不建议在本项目采用**。此处仅作记录。

### 10.2 Windows 版本支持现状（修正第 8 节方案 A-兼容性复测的评估）

按微软官方发布信息（2026-12-08 更新）：

| 版本 | 上市日期 | 家用版 / 专业版结束支持 | 状态 |
| --- | --- | --- | --- |
| **26H2** | **2026-09-29** | 2028-10-10 | **当前主流正式版** |
| 26H1 | 2026-02-10 | 2028-03-14 | 仅面向 2026 年新上市设备 |
| 25H2 | 2025-09-30 | 2027-10-12 | 支持中 |
| 24H2 | 2024-10-01 | **2026-10-13** | **已停止支持** |
| 23H2 | 2023-10-31 | **2026-11-10** | **已停止支持** |

**影响**：

1. 初版把 26H2 记为「Insider/预览分支」是**错误的**（见第 1 节更正），26H2 是已正式发布的主流版本，**产品必须支持**。
2. 第 8 节「方案 A-兼容性复测」建议「若目标用户是 Win10 / 23H2–24H2 则复测 POC-2」，但 23H2、24H2 **均已停止支持**，复测对象为正在被淘汰的系统。**该方案战略价值接近零，不建议投入。**

### 10.3 半透明限制的归属修正（修正第 8 节对方案 A′ 的评价）

`MiHomePanel` 项目 2026-11-20 在 `SHELLDLL_DefView` 上的实测：

> 「贴桌面」= `SetParent` 到 `SHELLDLL_DefView` + `SetWindowRgn` 圆角 + 提顶 → 能画、排在图标之上、`Win+D` 仍可见、点击可达、四角不遮挡图标。但**不能带 `WS_EX_LAYERED`**——带了整窗不渲染，去掉立刻正常，整窗 alpha 也救不回来。该档只能不透明底板 + 圆角裁剪，`widget_opacity` 在该档不生效。

该实测与本次 POC 方案 F 的结论一致（`alpha=70` 仍渲染为不透明深色块，无法与下方图标做 alpha 混合）。

**修正说明**：第 8 节把「无法实现图标后半透明背景」列为方案 A′ 的缺点，暗示方案 B 可以做到，此表述**不准确**。准确表述是：

- **只要保留原生图标，任何方案都无法实现「图标后方的半透明背景」**——这是 Windows 11 24H2+ 的平台约束，方案 A′、方案 A 兼容性复测均适用。
- 方案 B 之所以「不受限」，是因为它**放弃了原生图标**，改为自行绘制——代价见第 8 节方案 B 的风险列。

因此「无法半透明」**不构成方案 A′ 相对其他方案的劣势**，评估方案 A′ 时不应以此为主要扣分项。

### 10.4 折叠语义需要重新定义

POC-6 结论为「方案 A 下无法单独隐藏组内图标」，第 8 节方案 A′ 沿用了「折叠隐藏仍无干净方式」的说法。结合 POC-3 已验证的移动能力，**折叠语义应改为「移动」而非「隐藏」**：

| 状态 | 行为 | 可行性 |
| --- | --- | --- |
| 折叠分组 | 组内图标**移回桌面自由区**（非隐藏），归属记录保留在数据库 | POC-3 已证明 `SelectAndPositionItems` 可移动图标 |
| 展开分组 | 按数据库归属记录与 `SortOrder` **移回分组内容区** | 同上 |

即 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 第 8 节 **D-9 的「建议默认值」列**（隐藏分组时组内图标临时回到桌面自由区、归属记录保留；显示时恢复排布）。该方案在 POC-3 已验证的能力范围内，**可行**。

需在 M3 设计时确认的细节：折叠期间桌面自由区的落点规则（避免与未分组图标重叠）、展开时图标被用户手动移动后的冲突处理。

### 10.5 方案评估结论

| 方案 | 评估结论 |
| --- | --- |
| 方案 B（自建显示层） | **不建议**。POC-6 证明原生图标无法单独隐藏，方案 B 用 `FWF_NOICONS` 隐藏全部图标后，未分组图标也由软件绘制——**软件崩溃时用户桌面图标全部消失**。一个桌面工具崩溃后让用户所有图标消失，其严重程度远高于「没有半透明背景」。此外需重做图标提取、`IContextMenu` 右键菜单、重命名、回收站、拖放 |
| 方案 A′（上方镂空覆盖层） | **建议采纳**。第三方已实测可行（第 10.3 节）；保留全部原生交互（桌面整理软件的核心能力）；成本最低；**最坏情况仅覆盖层未绘制，原生桌面完好无损**。需接受「不透明底板 + 圆角裁剪」替代半透明背景 |
| 方案 A-兼容性复测 | **不建议**。复测对象（23H2 / 24H2）已停止支持，26H2 为当前主流正式版无法回避（第 10.2 节） |

**核心判断**：方案 B 被低估的不是工作量，而是**风险等级**。方案 A′ 的最坏情况是「覆盖层没画出来」，方案 B 的最坏情况是「用户桌面图标全部消失」。

### 10.6 采纳方案 A′ 需要补的前置工作

1. **定向验证（建议 0.5 天）**：验证「`SetParent` 到 `SHELLDLL_DefView` + 标题栏 / 边框 + 内容区点击穿透 + **不带 `WS_EX_LAYERED`**」的确切形态。第三方已证明全屏底板可行，但本项目场景为**多个小面板 + 边框镂空**，需自行确认。
2. **桌面壳层只读约束**：`MiHomePanel` 实测警告「桌面窗口只许读，唯一允许的写操作是把自己的窗口挂进 `DefView`；反过来写它（改 z 序 / 尺寸）会把 `SHELLDLL_DefView` / `SysListView32` 写成 0×0、用户桌面图标全消失」。该约束需写入 `ShellIntegration` 的实现规范。
3. **Explorer 重启处理必须提前**：`MiHomePanel` 实测「真杀 `explorer.exe` 后，挂在 `DefView` 上的窗口 0.03 秒内被一起销毁，且察觉不到（`IsWindow` 仍为真、句柄已死）」。POC-4 当时因门禁被跳过，但**方案 A′ 的存活完全依赖 `DefView`**，该项不是可选项，需在 M2 正式开发前完成验证。
4. **修正版本描述**：第 1 节版本性质、第 8 节方案评估已在本节更正；[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 的 M2.0 执行结果、R1 / R2 / R5 / R10、D-9 / D-11 已同步修订。README 当前的 M2.0 状态描述**无错误表述**，待 D-11 确认后再更新为最终方案。

### 10.7 外部信息来源

| 用途 | 来源 |
| --- | --- |
| 26H2 层级实测结论（第 10.1 节） | `GuoJikun/desktop-wallpaper` `docs/design.md`（策略清单与实测数据） |
| Windows 版本支持周期（第 10.2 节） | Microsoft Learn「Windows 11 版本信息」「支持的 Windows 客户端版本」 |
| `SHELLDLL_DefView` 挂载与 `WS_EX_LAYERED` 限制（第 10.3 节） | `scnf-8848/MiHomePanel` `docs/reference/README.md`（2026-11-20 层级实测） |

> 上述外部来源为第三方项目文档与微软官方页面，**未在本次评审中逐一复现其全部实测数据**。第 10.6 节的定向验证即为对本项目场景的独立确认。

## 11. 方案 A′ 定向验证与审批结论核实（2026-12-19，开发方独立验证）

### 11.1 审批报告事实核实

| 报告内容 | 核实结果 |
| --- | --- |
| 26H2（Build 26300）为 2026-09-29 正式发布的主流版本；23H2 / 24H2 家用版 / 专业版均已停止支持 | **属实**。微软生命周期信息与第三方构建清单均显示 26H2 可用日期 2026-09-29、结束支持 2028-10-10；24H2 结束支持 2026-10-13；23H2 结束支持 2026-11-10。初版将 26H2 描述为「Insider/预览分支」确实不准确，更正是必要的 |
| 第三方项目 `GuoJikun/desktop-wallpaper` 的 26H2 探测结论 | **属实**。其仓库与 `wallpaper-probe-26h2.md` 可查，记录「`0x052C` 返回成功但无效果 / WorkerW 无用 / Progman 子窗口不参与合成 / `SHELLDLL_DefView` 是壁纸与图标分界」，与本次 POC-2 方案 A/B/D 逐条一致 |
| `MiHomePanel` 的 `SHELLDLL_DefView` 挂载与 `WS_EX_LAYERED` 限制 | **与本次实测一致**：本次 POC-2 方案 F 用 `UsesPerPixelOpacity=true`（分层子窗口）在 `alpha=70` 时仍渲染为不透明块；移除分层、改用普通子窗口 + `SetWindowRgn` 后渲染正常（见 11.2） |
| D-9「折叠 = 图标移回桌面自由区」 | **成立**：POC-3 已证明 `SelectAndPositionItems` 可移动图标并精确恢复原位；折叠语义改为移动而非隐藏在能力范围内 |
| 方案 B 风险高于方案 A′、建议采纳 A′ | **判断合理**：方案 B 需隐藏全部原生图标，崩溃时未分组图标也消失，且需重做图标绘制 / 右键菜单 / 重命名 / 回收站 / 拖放；A′ 保留原生图标与交互，最坏情况仅覆盖层缺失。**但 A′ 必须通过定向验证才可采纳，已在本节完成确认** |

### 11.2 方案 A′ 定向验证（本机 Windows 11 26H2，2560×1600 @150% DPI）

使用与生产代码相同的窗口形态（`HwndSource` 子窗口、`ParentWindow = SHELLDLL_DefView`、`WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS`、无 `WS_EX_LAYERED`、`SetWindowPos(HWND_TOP)`、`SetWindowRgn` 镂空内容区）实测：

| 验证项 | 结果 | 证据 |
| --- | --- | --- |
| 多镂空面板渲染 | **通过** | 两个分组（「常用软件」展开、600×420 区域；「工作文件」折叠为仅标题栏）同时显示；标题栏与 3 DIP 边框为不透明底色 + 圆角裁剪，内容区完全透明露出原生图标 |
| 命中测试（内容区点击穿透） | **通过** | `WindowFromPoint`：标题栏 / 边框 → 面板 `HwndWrapper`（`parent = SHELLDLL_DefView`）；面板内容区、其他面板内容区、面板外 → `SysListView32`（原生桌面图标视图），原生双击 / 右键 / 拖拽不受影响 |
| `Win+D` 显示桌面 | **通过** | 按 `Win+D` 后镂空面板仍显示在桌面上，且内容区图标正常 |
| Explorer 重启恢复 | **通过** | 强杀 `explorer.exe` 后旧 DefView 变为 0、旧面板 `IsWindow = false`；Explorer 自动重启产生新 DefView，面板宿主 300 ms 内检测到变化并在新 DefView 上重建面板，截图确认恢复（实现同时校验 DefView 句柄与 `IsWindow`，无需依赖报告所述「`IsWindow` 仍为真」的脆弱判断） |
| 生产代码集成（`MonitorService` + `ShellDesktopIconHost` + `WpfDesktopGroupPanelHost`） | **通过** | 枚举 69 个图标；测试文件夹图标从 `(35,1406)` 移动到目标 `(495,470)` 后读取位置精确为 `(495,470)`（对齐原生网格第 4 列第 4 行）；折叠面板只渲染标题栏；随后恢复到原位置成功 |

结论：**方案 A′ 在目标环境可行**，D-11 确认采用方案 A′；不触碰 / 不反向写 `SHELLDLL_DefView` / `SysListView32`（只读枚举 + 挂载自身窗口 + 移动原生图标位置），符合「只读 + 挂载」安全约束。

### 11.3 采纳方案 A′ 后需要接受的偏差与后续修订

1. **无法呈现图标后方的半透明背景**：分组背景改为不透明标题栏 / 边框 + 内容区镂空；`DesktopGroup.Opacity` 字段保留，但桌面层无法做 alpha 混合，其界面呈现形式需在 M3 视觉设计前重新确认（不得伪称已实现半透明）。
2. **折叠 / 隐藏分组**：按 D-9 改为将组内图标移回桌面自由区（归属记录保留），展开时移回内容区；不再提供单图标隐藏。
3. **原生网格对齐**：POC-3 实测 `FWF_SNAPTOGRID` 开启，150% DPI 网格为 115×117 物理像素且位置受可见桌面钳制；M2.3 正式排布需读取原生 `GetSpacing` 并与之对齐（`GroupGridMetrics` 88×96 仅作参考基线）。
4. 计划文档 [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) 中 M2 状态、D-9 / D-11、M2.2 / M2.3 / M3.3 / M3.4 及接口文档 [INTERFACES.md](INTERFACES.md) 的 `IDesktopIconHost`（移除单图标隐藏、增加 `monitorId` 参数）已同步修订。
