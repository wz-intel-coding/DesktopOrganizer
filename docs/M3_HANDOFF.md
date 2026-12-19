# Desktop Organizer M3 启动交接单

> 用途：把 M2 审查结论与 M3 前置决策交接给下一阶段开发者（人或 AI），作为开工依据。
> 依据：[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md)（D-8 / D-11 已更新）、[M2_POC_RESULTS.md](M2_POC_RESULTS.md)、[INTERFACES.md](INTERFACES.md)
> 日期：2026-12-19
> 状态：M2 已验收合并并打标签 `m2-desktop-integration`；M3 两个前置决策已敲定，可开工（第 5 节开工顺序 1–3 步已在 `feature/m3-desktop-management` 分支完成）

---

## 1. 项目当前状态

| 项 | 值 |
| --- | --- |
| 分支 | `main`（M2 已合并） |
| 最新提交 | `0cefbf1` merge: 合并 M2 Windows 桌面集成（方案 A′，M2.1–M2.6） |
| 标签 | `m1-base-framework`、`m2-desktop-integration` |
| 构建 | `dotnet build DesktopOrganizer.slnx` → **0 错误 0 警告** |
| 测试 | `Core.Tests` 33 + `Desktop.Tests` 18 = **51 项全部通过**（`Widgets.Tests` 仍为空工程，M4 填充） |
| SDK | `global.json` 锁定 **11.0.101**，目标框架 `net10.0` / `net10.0-windows` |
| 验证环境 | Windows 11 26H2（Build 26300.10253，**2026-09-29 正式发布版**），单显示器 2560×1600 @150% DPI |

### 已完成里程碑

| 里程碑 | 状态 | 关键产出 |
| --- | --- | --- |
| M1 项目基础框架 | ✅ 已验收 | MVVM 架构、SQLite 4 表、托盘、单实例、日志、会话标记、全局异常捕获 |
| M2 Windows 桌面集成 | ✅ 已验收 | 方案 A′ 镂空分组面板、图标枚举/移动、拖拽归属判定、Explorer 重启恢复、持久化 |

---

## 2. 已敲定的两项前置决策

### D-8 分组重名规则 —— 已确认

**决策：不允许重名（不区分大小写，忽略首尾空白），最长 30 字符。**

理由：

1. 与 M3.6 自动整理直接耦合。`INTERFACES.md` 6.1 规定自动整理按分类中文名（应用程序 / 图片 / 文档 / 视频 / 文件夹 / 其他）复用或创建同名分组。其中「**文件夹**」与 M3.1 默认分组字面重叠——不允许重名时，「存在则复用、不存在则创建」的语义才是确定的。
2. 允许重名会让「自动分类取最早创建的同名分组」变成用户无法理解的隐式规则，且界面上两个同名标题栏无法区分。

**实现约束**：

- 在 `DesktopGroupService` 服务层用 `StringComparer.OrdinalIgnoreCase` 校验。
- **不要在 `DesktopGroups.Name` 加 DB 唯一约束**。SQLite 的 `COLLATE NOCASE` 只覆盖 ASCII 大小写，中文分组名（全角 / 半角等）仍需服务层统一判定，DB 约束会给出与服务层不一致的报错。

**当前缺口（需 M3.1 补齐）**：

`DesktopGroupService.CreateGroupAsync` 与 `RenameGroupAsync` **均未实现查重**。现有 `NormalizeName()` 只做三件事：

```csharp
private static string NormalizeName(string name)
{
    var normalized = name?.Trim() ?? string.Empty;
    if (normalized.Length == 0) { throw new ArgumentException("分组名称不能为空。", nameof(name)); }
    if (normalized.Length > MaxNameLength) { throw new ArgumentException($"分组名称不能超过 {MaxNameLength} 个字符。", nameof(name)); }
    return normalized;
}
```

`RenameGroupAsync` 需额外注意：**排除自身**再判重（把「工作文件」改名为「工作文件」不应报错）。

### D-11 `Opacity` 语义 —— 已确认

**决策：V1 从分组外观中移除透明度控件，字段保留但不暴露给用户。**

理由：

1. 方案 A′ 下 `WS_EX_LAYERED` 不可用（带上后整窗不渲染、整窗 alpha 也无法恢复，见 [M2_POC_RESULTS 第 10.3 节](M2_POC_RESULTS.md#103-半透明限制的归属修正修正第-8-节对方案-a-的评价)）。三个候选语义——「不生效」「仅标题栏明暗」「伪称半透明」——前两个等于没有功能，第三个违反 M3.4「不得伪称已实现桌面半透明」。
2. 暴露一个拖了没反应的滑块会让用户以为软件损坏。

**字段保留不删**：`DesktopGroup.Opacity`（默认 0.60）、DDL 列、`DesktopGroupPanel.Opacity` 全部保留。将来若找到可行方案或切换方案 B，无需数据迁移。

**当前缺口（需 M3 处理）**：

`Opacity` 当前是**死字段**——全链路存在但渲染层不用：

```text
DesktopGroup.Opacity (0.60)
  → DesktopLayoutCoordinator.ToPanelDescriptor() 传入
    → DesktopGroupPanel.Opacity
      → WpfDesktopGroupPanelHost.CreatePanel()  ← 完全未使用
```

面板只用 `BackgroundColor` 画不透明标题栏与边框。**这不是 bug，是方案 A′ 的必然结果**，但 UI 上不能留承诺。

**配套修订清单**：

| 位置 | 需改为 |
| --- | --- |
| `App/ViewModels/AppearanceViewModel.cs` | `PlannedFeatures` 中「分组透明度：0%–100% 实时预览并保存」删除或改写 |
| `IMPLEMENTATION_PLAN.md` M3.4 | 已更新（本次交接同步） |
| 「外观设置」页 | 提供主题 + 标题栏 / 边框颜色，**不提供分组透明度控件** |

**例外（验收时注意）**：M4 小组件**不受此限制**。`WidgetHost` 是独立顶层窗口（不在 `DefView` 下），可正常用 `WS_EX_LAYERED` 做半透明，`INTERFACES.md` 6.4 的 `backgroundOpacity` 契约仍然有效。**V1「透明度设置」功能由小组件承载，仅分组不具备**。

---

## 3. M2 遗留问题

### 3.1 空闲 CPU 超标 4 倍（建议 M3 之前处理）

M2.6 实测：**空闲单核 CPU 约 4.06%，工作集 129.2 MB**，已超过 D-10「空闲 CPU 平均 ≤ 1%」目标。

来源是两个轮询定时器：

| 定时器 | 位置 | 间隔 | 作用 |
| --- | --- | --- | --- |
| `_watchTimer` | `ShellDesktopIconHost` | 600 ms | 快照轮询检测图标移动 / 增删改名 |
| `_shellWatchTimer` | `WpfDesktopGroupPanelHost` | 300 ms | 监测 `SHELLDLL_DefView` 句柄变化 |

**建议把这项从 M5 提前到 M3 之前**。M3 会新增拖拽、排序、自动整理等高频交互，轮询负载只会更高；届时再改的改动面比现在大。

M2.6 已列出候选方向：改用 `SHChangeNotifyRegister` 等 Shell 通知替代轮询、复用 Shell COM 会话减少枚举开销、降低轮询频率。

**已处理（M3 开工前，2026-12-19，`feature/m3-desktop-management`）**：

- `ShellDesktopIconHost` 复用桌面 Shell COM 会话（失败或 DefView 变化时自动重置重建），`GetSpacing` 按会话缓存；
- `DesktopShellSession` 按 PIDL 内容缓存图标元数据（路径 / 显示名 / 是否文件夹）：常态轮询每图标仅 `Item` + `GetItemPosition` 两次跨进程调用，仅新增 / 重命名 / 变化的项才调用 `IShellItem` 解析；
- 轮询间隔：`_watchTimer` 600 → 1200 ms，`_shellWatchTimer` 300 → 1000 ms；
- 25 秒长窗口稳态采样：单核 CPU 约 **0.56%–0.62%**（原 4.06%），工作集约 126–128 MB，已满足 D-10「空闲 CPU 平均 ≤ 1%」目标。

### 3.2 环境限制未验证项（M5 补验）

用户已确认接受，作为环境限制保留：

- 双显示器 / 不同 DPI 组合 / 分辨率变化（当前仅单屏 150% DPI；`DesktopCoordinateConverter` / `MonitorService` 逻辑与单元测试已覆盖）
- Windows 10 兼容性（当前仅 Win11 26H2）

---

## 4. 方案 A′ 的硬约束（M3 开发必须遵守）

违反任一条会导致面板不渲染或用户桌面图标消失。

| 编号 | 约束 | 原因 |
| --- | --- | --- |
| 1 | **禁止 `WS_EX_LAYERED` 与 `UsesPerPixelOpacity`** | 实测带上后整窗不渲染，整窗 alpha 也无法恢复 |
| 2 | **只读 + 挂载，不反向写桌面壳层** | 反向改 `DefView` / `SysListView32` 的 z 序或尺寸会把它写成 0×0，用户图标全部消失 |
| 3 | **内容区用 `SetWindowRgn` + `RGN_DIFF` 镂空** | 内容区必须完全由原生 `SysListView32` 处理（点击穿透） |
| 4 | **Explorer 重启后必须重建面板** | 挂 `DefView` 的窗口在 `explorer.exe` 被杀后 0.03 秒内被一并销毁，且 `IsWindow` 仍为真、句柄已死 |
| 5 | **原生图标无法单独隐藏** | 移出屏幕会被钳制回可见网格；折叠语义必须用「移动」而非「隐藏」（D-9） |

---

## 5. M3 开工建议顺序

1. **补 `DesktopGroupService` 重名校验**（D-8）—— M3.1 的创建校验直接依赖它。
2. **修正 `Opacity` 相关 UI 承诺**（D-11）—— 删掉 `AppearanceViewModel` 的透明度条目，避免 M3 做出无效控件。
3. **考虑先处理 CPU 优化**（3.1）—— 改动面比 M3 之后小。
4. **再进入 M3.1 默认分组与生命周期** —— 注意默认分组「文件夹」与自动整理分类名重叠的处理。

M3 详细任务拆分见 [IMPLEMENTATION_PLAN.md M3 章节](IMPLEMENTATION_PLAN.md#m3-桌面管理功能)。

---

## 6. 关键文件索引

| 路径 | 内容 |
| --- | --- |
| `src/DesktopOrganizer.App/App.xaml.cs` | 组合根、生命周期、全局异常捕获、桌面层接入 |
| `src/DesktopOrganizer.Core/Services/DesktopGroupService.cs` | 分组 CRUD（**缺重名校验**） |
| `src/DesktopOrganizer.Core/Services/DesktopItemService.cs` | 归属、移出、排序、重命名同步 |
| `src/DesktopOrganizer.Core/Services/GroupHitTester.cs` | 图标中心点命中判定（内容区、折叠排除、Z 序） |
| `src/DesktopOrganizer.Core/Services/GroupIconGridLayout.cs` | 组内网格排布与 `SortOrder` 计算 |
| `src/DesktopOrganizer.Core/Services/DesktopCoordinateConverter.cs` | 虚拟桌面 ↔ 显示器相对坐标换算 |
| `src/DesktopOrganizer.Desktop/DesktopHost/WpfDesktopGroupPanelHost.cs` | 方案 A′ 面板宿主（**`Opacity` 未使用**） |
| `src/DesktopOrganizer.Desktop/DesktopItems/DesktopLayoutCoordinator.cs` | 分组数据 ↔ 桌面图标位置双向同步 |
| `src/DesktopOrganizer.Desktop/ShellIntegration/ShellDesktopIconHost.cs` | Shell COM 图标枚举 / 移动 / 600 ms 轮询 |
| `src/DesktopOrganizer.Desktop/ShellIntegration/DesktopShellSession.cs` | `SHELLDLL_DefView` 定位 |
| `src/DesktopOrganizer.Desktop/ShellIntegration/ShellInterop.cs` | Shell COM / Win32 互操作定义 |
| `src/DesktopOrganizer.Infrastructure/Windows/MonitorService.cs` | 显示器枚举与 DPI |
| `src/DesktopOrganizer.Infrastructure/Configuration/FileSessionMarkerService.cs` | `session.lock` 异常退出检测 |
| `tests/Desktop.Tests/DesktopLayoutCoordinatorTests.cs` | 协调器 5 项测试 |
| `tests/Core.Tests/DesktopGroupServiceTests.cs` | 分组服务测试 |

---

## 7. 常用命令

```powershell
# 构建（必须 0 错误 0 新增警告）
dotnet build DesktopOrganizer.slnx

# 全部测试
dotnet test DesktopOrganizer.slnx

# 仅 Core / Desktop 测试
dotnet test tests/Core.Tests/Core.Tests.csproj
dotnet test tests/Desktop.Tests/Desktop.Tests.csproj
```

提交规范与分支约定见 [README.md](../README.md#开发与-git-协作规范)：M3 应在 `feature/m3-desktop-management` 分支开发，验收后合并 `main` 并打标签 `m3-desktop-management`。

---

## 8. 未决事项（M3 期间确认）

| 编号 | 事项 | 需确认时点 |
| --- | --- | --- |
| D-9 | 折叠时图标移回桌面自由区的**落点规则**与冲突处理（折叠期间被用户手动移动后如何处理） | **已确认（2026-12-19）**：折叠释放到自由区空槽（避开已占用槽位与分组区域，冲突优先保留用户位置）；折叠期间用户手动移动以用户最后位置为准（不自动拉回；拖入其他展开分组则改归该组，停留在自由区则移出分组）；展开时按归属与 `SortOrder` 将仍在组内的图标移回内容区。详见 IMPLEMENTATION_PLAN D-9 |
| D-10 | 空闲资源占用目标（当前 4.06% vs 目标 1%） | M5 开始前（注：空闲 CPU 已在 M3 开工前优化至 0.56%–0.62%） |
