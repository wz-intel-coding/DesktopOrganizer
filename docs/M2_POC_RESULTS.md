# Desktop Organizer M2.0 底层技术验证（POC）结果

> 依据：[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M2.0 门禁、[M1_REVIEW.md](M1_REVIEW.md) 第 8 节执行建议、[`桌面整理开发.pdf`](../桌面整理开发.pdf) 第 3.2 节
> 分支：`feature/m2-desktop-integration`
> 日期：2026-12-19
> 结论：**POC-2 未通过（严格定义），触发门禁停止条件；不进入 M2.1 正式开发，等待方案决策**

## 1. 验证环境与方法

| 项目 | 内容 |
| --- | --- |
| 操作系统 | Windows 11 26H2（Build 26300.10253，Insider/预览分支） |
| 显示器 | 单显示器 2560×1600，系统缩放 150%（物理像素坐标） |
| 运行时 | .NET SDK 11.0.101，`Microsoft.WindowsDesktop.App 10.0.16` |
| 桌面图标 | 68 个真实桌面项目 + 1 个测试文件夹 `DesktopOrganizer_PocTest` |
| 原型位置 | `src/DesktopOrganizer.Desktop/ShellIntegration/ShellInterop.cs`（Shell COM / Win32 互操作定义） |
| 验证方式 | 临时 WPF/Win32 验证程序（不提交仓库）调用原型代码；桌面截图与返回值日志对照；全部操作后恢复原状 |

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
| **方案 B：自建桌面显示层**（原方案备选） | 隐藏原生桌面图标（`FWF_NOICONS` 或等价机制），由软件自行渲染图标层、分组半透明背景、折叠与隐藏 | 完全掌控分组视觉、折叠隐藏、排序、背景透明；不受系统图标视图不透明限制 | 工作量大：需自行实现图标绘制（Shell 图标提取）、双击 / 右键系统菜单（Shell 上下文菜单）、重命名、删除到回收站、打开位置、拖拽等；需处理原生桌面恢复与崩溃兜底 |
| **方案 A′：原生图标 + 上方镂空覆盖层** | 保留原生图标与交互；面板改为在 `SHELLDLL_DefView` 上方显示标题栏 / 边框（内容区不绘制背景或仅绘制不遮挡图标的外框），分组背景透明度只能作用于标题栏 / 边框或改为“区域高亮” | 保留原生文件操作，实现成本最低 | 无法实现原方案“图标后方的半透明分组背景面板”与完整透明度效果；折叠隐藏组内图标仍无干净方式（需另行限制或改用其他交互） |
| **方案 A-兼容性复测** | 在目标 Windows 10 / Windows 11 23H2、24H2 真机上复测 `Progman / WorkerW` 与 `SHELLDLL_DefView` 层级 | 若这些系统上 WorkerW 方案可用且目标用户不包含 26H2，可继续方案 A | 当前 26H2 环境持续不可用；需要额外测试机器并明确支持的系统范围 |

建议：

1. 若产品目标系统**包含 Windows 11 26H2 及后续版本**，建议评估**方案 B**（或明确降级视觉需求采用方案 A′）；
2. 若用户群主要在 Windows 10 / 11 23H2–24H2，建议先在对应真机复测 POC-2，再决定是否保留方案 A；
3. 无论选择哪种方案，`POC-1`、`POC-3` 的 Shell 接口经验与本次补齐的纯规则单元测试均可复用。

## 9. 本次同时完成的代码与测试

- `src/DesktopOrganizer.Desktop/ShellIntegration/ShellInterop.cs`：`IShellWindows`、`IOleServiceProvider`、`IShellBrowser`、`IFolderView`、`IFolderView2`、`IShellItem` COM 定义与桌面 Win32 P/Invoke（M2.0 原型，作为后续实现基础）。
- `src/DesktopOrganizer.Core/Services/`（纯规则，方案 A / B 均复用）：
  - `GroupGridMetrics.cs`（布局常量）；
  - `GroupHitTester.cs`（图标中心点命中判定、内容区、折叠排除、Z 序）；
  - `GroupIconGridLayout.cs`（列数、网格坐标、按位置排序）；
  - `DesktopCoordinateConverter.cs`（虚拟桌面 ↔ 显示器相对坐标换算）。
- `tests/Desktop.Tests/`：上述纯规则 13 个单元测试，全部通过（`Core.Tests` 26 个 + `Desktop.Tests` 13 个，共 39 个测试通过，构建 0 警告 0 错误）。
