# Desktop Organizer M3 评审报告

> 用途：M3 独立评审结论、缺陷清单与修复指引，以及 M4 启动建议。
> 依据：[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M3 章节、[INTERFACES.md](INTERFACES.md)、[M2_POC_RESULTS.md](M2_POC_RESULTS.md)、[M3_HANDOFF.md](M3_HANDOFF.md)
> 评审对象：`main` 分支，标签 `m3-desktop-management`（提交 `1481431`）
> 日期：2026-12-19
> 结论：**M3 达标，可进入 M4；建议先修复缺陷 1（数据正确性），缺陷 2 / 3 可与 M4 并行**

---

## 1. 评审范围与方法

| 环节 | 方式 |
| --- | --- |
| 交付范围 | `git diff 0cefbf1..1481431`（45 个文件，+4171 / -170 行） |
| 代码审查 | 逐文件阅读 M3 新增与修改的实现，重点看协调器、面板宿主、自动整理、默认分组、Shell 文件操作 |
| 构建验证 | `dotnet build DesktopOrganizer.slnx` |
| 测试验证 | `dotnet test DesktopOrganizer.slnx` |
| 契约核对 | 对照 `IMPLEMENTATION_PLAN.md` M3 验收清单与 `INTERFACES.md` 接口定义 |

评审环境：Windows 11 26H2（Build 26300.10253），.NET SDK 11.0.101。

---

## 2. 评审结论摘要

**M3 达标。** 实测复核：构建 **0 错误 0 警告**，`Core.Tests` 55 项 + `Desktop.Tests` 32 项 = **87 项全部通过**，已合并 `main` 并打标签 `m3-desktop-management`。

M2 遗留的 3 个问题全部解决：

| M2 遗留问题 | M3 处理 | 验证结果 |
| --- | --- | --- |
| 空闲 CPU 4.06%，超 D-10 目标（≤1%）4 倍 | 复用 Shell COM 会话 + `DesktopShellSession` 按 PIDL 缓存图标元数据 + 轮询 600→1200 ms、DefView 监测 300→1000 ms | 25 秒稳态采样 **0.56%–0.62%**，达标 |
| `Opacity` 死字段但 UI 有承诺 | 外观页移除透明度控件，`AppearanceViewModel` 增加 D-11 说明文案 | 符合 D-11 |
| `DesktopGroupService` 缺重名校验 | 新增 `EnsureNameNotTaken`，`RenameGroupAsync` 用 `excludeGroupId` 排除自身 | 符合 D-8 |

值得肯定的实现：

- `DesktopFreeSlotFinder` 抽为纯函数，可完全脱离真实桌面单测。
- `ArrangeGroupIconsCoreAsync` 把系统虚拟图标（`FilePath == null`）也计入占用槽位，避免排布时顶替。
- `ShellFileService.DeleteToRecycleBinAsync` 用 `SHFileOperationW` + `FOF_ALLOWUNDO` 强制进回收站，禁止永久删除。
- `GroupNameDialog` 与服务层双重名称校验（UI 先拦空值与长度，服务层再查重）。

**发现 1 个严重缺陷、1 个中等问题、1 个轻微问题**，均不涉及架构，修复成本低。

---

## 3. 缺陷清单

### 缺陷 1（严重）：隐藏全部分组后，拖入图标仍会写入归属并被移动

**位置**：`src/DesktopOrganizer.Desktop/DesktopItems/DesktopLayoutCoordinator.cs`

- `HandleMovedIconCoreAsync`（第 547 行）
- `ArrangeGroupIconsCoreAsync`（第 592 行）

**问题**：拖拽归入判定路径**没有检查 `_groupsVisible`**。该字段在 `ReloadAndApplyAsync`（第 76 行）、`SetAllGroupsVisibleAsync`（第 316 行）、`SetCollapsedAsync`（第 276 行）、`RefreshPanelCoreAsync`（第 392 行）中被正确使用，但 `HandleMovedIconCoreAsync` 遗漏了。

```csharp
// 第 547 行起 —— 无 _groupsVisible 检查
private async Task HandleMovedIconCoreAsync(string filePath, IReadOnlyList<DesktopIconInfo> icons)
{
    var icon = icons.FirstOrDefault(...);
    if (icon is null) { return; }

    var groups = await _groupService.GetGroupsAsync();
    var topToBottom = groups.OrderByDescending(group => group.SortOrder).ToList();
    var center = new PixelPoint(icon.X + icon.Width / 2, icon.Y + icon.Height / 2);
    var targetGroup = GroupHitTester.FindTargetGroup(topToBottom, center);   // ← 隐藏时仍判定
    var existing = await _itemService.GetByFilePathAsync(filePath);

    if (targetGroup is null) { ... return; }

    if (existing is null || !string.Equals(existing.GroupId, targetGroup.Id, StringComparison.Ordinal))
    {
        await _itemService.AssignToGroupAsync(filePath, icon.DisplayName, targetGroup.Id);   // ← 写入归属
    }
    ...
    await ArrangeGroupIconsCoreAsync(targetGroup, icons);   // ← 只检查 IsCollapsed，不检查 _groupsVisible
}
```

**后果**：

用户点击「隐藏全部分组」后，面板全部隐藏、组内图标已释放到自由区、归属记录按设计保留。此时用户把任意图标拖到**原先某个分组所在的屏幕区域**——该位置面板已不可见，用户看不到任何提示——但图标会被：

1. 写入该分组的归属记录（`AssignToGroupAsync`）
2. 被 `ArrangeGroupIconsCoreAsync` 移动到该分组内容区

这与 M3.5「隐藏时组内图标移回桌面自由区，归属记录保留」的设计承诺直接矛盾：隐藏状态下用户只是在整理自己的自由区，不应触发任何归属变更。

**修复建议**：

在 `HandleMovedIconCoreAsync` 开头增加守卫，隐藏状态下拖动图标直接返回：

```csharp
private async Task HandleMovedIconCoreAsync(string filePath, IReadOnlyList<DesktopIconInfo> icons)
{
    if (!_groupsVisible)
    {
        // M3.5：隐藏全部分组时面板不可见，拖动图标不应触发归属变更
        return;
    }

    var icon = icons.FirstOrDefault(...);
    ...
}
```

**验收方式**：

1. 创建 2 个展开分组，各自放入若干图标
2. 点击「隐藏全部分组」，确认面板消失、图标回到自由区
3. 把一个未分组图标拖到某个分组原先所在的屏幕区域
4. **预期**：归属记录不变、图标位置不变、无「图标归入分组」日志
5. 点击「显示全部分组」，确认分组恢复且归属与隐藏前一致

**优先级**：高。这是数据正确性问题，且 M4 会新增「显示 / 隐藏全部组件」，与「隐藏全部分组」的交互会放大该问题。

---

### 缺陷 2（中）：自动整理依赖全量重载兜底排布，会导致无关分组图标跳动

**位置**：

- `src/DesktopOrganizer.Core/Services/AutoOrganizeService.cs` —— `ApplyAsync`（第 86 行）
- `src/DesktopOrganizer.App/ViewModels/DesktopOrganizeViewModel.cs` —— `AutoOrganizeAsync`（第 242 行）

**问题**：

`ApplyAsync` 只写归属记录，**不排布图标**（第 124 行仅调用 `AssignToGroupAsync`）。排布靠 ViewModel 随后调用全量重载兜底：

```csharp
// DesktopOrganizeViewModel.cs 第 258-260 行
await _autoOrganizeService.ApplyAsync(preview);
await _coordinator.ReloadAndApplyAsync(force: true);   // ← 全量重载兜底排布
await RefreshAsync();
```

`ReloadAndApplyAsync` 会先 `HideAllPanelsAsync` 再重建所有面板，并对**所有展开分组**重排图标。自动整理通常只影响 1–6 个分类分组，但全量重载会让未受影响的分组图标也被重排一遍。

**需要说明的两点**：

1. **这不是契约违反**。`IAutoOrganizeService.ApplyAsync` 的接口注释明确写的是「按需创建同名分组并写入归属，**不移动源文件**」，当前实现符合该契约。但 [IMPLEMENTATION_PLAN.md M3.6](IMPLEMENTATION_PLAN.md) 第 3 条写的是「将对应图标归入分组**并排布**」，**文档与接口注释存在不一致**，建议一并对齐。
2. **修复必须遵守分层约束**。`AutoOrganizeService` 位于 `Core` 层，**不能依赖 `DesktopLayoutCoordinator`**（`Desktop` 层）。因此不能在该服务内部直接调用协调器排布。已核实 `AutoOrganizeService.cs` 当前确实不引用协调器或 `IDesktopGroupPanelHost`。

**修复建议**（推荐方案 A）：

在 ViewModel 中改为只对**受影响的分组**调用协调器已有的 `ArrangeGroupIconsAsync(groupId)`，替代全量重载：

```csharp
// DesktopOrganizeViewModel.cs
await _autoOrganizeService.ApplyAsync(preview);

// 只排布本次归类涉及的目标分组，避免全量重载导致无关分组图标跳动
var affectedGroupIds = ...;   // 由 ApplyAsync 返回，或由调用方按预览目标分组解析
foreach (var groupId in affectedGroupIds)
{
    await _coordinator.ArrangeGroupIconsAsync(groupId);
}

await RefreshAsync();
```

为支持该方案，建议 `ApplyAsync` 返回受影响的分组 ID 列表（接口签名变更需同步更新 `IAutoOrganizeService` 与文档），或由 ViewModel 在调用前后比对分组集合。

**备选方案 B**（改动最小）：保持现状，在 `IAutoOrganizeService.ApplyAsync` 的注释中明确「调用方须在 Apply 后触发目标分组排布」，并修正 `IMPLEMENTATION_PLAN.md` M3.6 的表述。

**优先级**：中。当前功能正确，属实现质量问题，可与 M4 并行。

---

### 缺陷 3（轻微）：新建分组落点不规避已有分组，可能直接重叠

**位置**：

- `src/DesktopOrganizer.App/ViewModels/DesktopOrganizeViewModel.cs` 第 127 行
- `src/DesktopOrganizer.Core/Services/AutoOrganizeService.cs` 第 111 行

**问题**：

两处使用同一算法取新分组落点：

```csharp
var bounds = DefaultGroupInitializer.ComputeDefaultBounds(monitor, groups.Count + 1)[^1];
```

`ComputeDefaultBounds` 按「主显示器右侧自上而下排列，底部超出则向左换列」生成 `count` 个默认位置，调用方取第 N+1 个。但该算法**假设所有已有分组仍在默认布局位置**。用户拖动过分组后，已有分组已不在默认位置，新分组可能直接盖在某个已有分组上。

已核实：两处均**无重叠检测**（`DesktopFreeSlotFinder` 只用于图标槽位，不用于面板落点）。

**修复建议**：

在 `DefaultGroupInitializer` 增加一个带重叠规避的落点计算方法（保持纯函数，便于单测）：

```csharp
/// <summary>为新分组寻找不与已有分组重叠的落点（优先默认布局位置，冲突时依次向右/下试探）。</summary>
public static PixelRect FindNonOverlappingBounds(
    MonitorDescriptor monitor,
    int candidateIndex,
    IReadOnlyList<PixelRect> existingRects)
```

调用方传入已有分组的矩形列表，取第一个不与任何已有矩形相交的位置。若工作区已排满，则回退到默认位置并在日志中告警。

**验收方式**：新建 4 个默认分组 → 把第 2 个拖到屏幕中间 → 再新建一个分组，确认新分组不与任何已有分组重叠。

**优先级**：低。属体验问题，不影响数据正确性。

---

## 4. 观察项（记录，不建议本期处理）

### 4.1 轮询降频是 CPU 与响应速度的权衡

CPU 从 4.06% 降到 0.56% 的代价是拖拽归入的识别延迟翻倍（600 ms → 1200 ms，最长 1.2 秒）。该取舍在空闲场景合理。

若 M4 之后用户反馈「拖进分组没反应」，根因在此处。建议在文档中记录该权衡，必要时提供可配置的轮询间隔。

### 4.2 自动整理的多行写入无事务

`AutoOrganizeService.ApplyAsync` 对 6 个分类、数十个图标逐个调用 `AssignToGroupAsync`，**无事务包裹**。中途崩溃会留下部分归类状态。

[INTERFACES.md 4.2](INTERFACES.md#42-sqlite-初始化约定) 要求「所有多行写入必须在事务中完成」。自动整理是典型的多行写入场景，建议后续补事务（与缺陷 2 的修复一并处理更划算）。

### 4.3 环境限制未验证项

与 M2 一致，作为环境限制保留至 M5：

- 双显示器 / 不同 DPI 组合 / 分辨率变化（当前仅单屏 150% DPI）
- Windows 10 兼容性（当前仅 Windows 11 26H2）

---

## 5. M4 启动建议

**结论：可以进入 M4。** 三个缺陷均不涉及架构，修复成本低。

M4 小组件功能与 M3 的耦合面很小：

| 前置条件 | 状态 |
| --- | --- |
| `IDesktopWidget` 统一接口 | M1 已预留 |
| `Widgets` 表与 `SqliteWidgetRepository` | M1 已实现 |
| `WidgetHost` 层级 | 独立顶层窗口，**不受方案 A′ 的 `WS_EX_LAYERED` 限制**，可正常做半透明（D-11 已明确） |
| `tests/Widgets.Tests` | 工程已建立，待填充（当前 `dotnet test` 输出「没有可用测试」） |

**建议的启动顺序**：

1. **先修缺陷 1**（隐藏状态归属错乱）——数据正确性问题，且 M4 新增「显示 / 隐藏全部组件」会与「隐藏全部分组」交互，放大该问题。
2. 修复缺陷 2、3（可与 M4 并行，不阻塞）。
3. 进入 M4.1 `WidgetHost` 宿主与生命周期。
4. M4 详细任务拆分见 [IMPLEMENTATION_PLAN.md M4 章节](IMPLEMENTATION_PLAN.md#m4-小组件功能)。

---

## 6. 缺陷修复跟踪

| 编号 | 缺陷 | 位置 | 优先级 | 建议动作 | 状态 |
| --- | --- | --- | --- | --- | --- |
| M3-1 | 隐藏全部分组后拖入图标仍写入归属并移动 | `DesktopLayoutCoordinator.cs:547` | **高** | `HandleMovedIconCoreAsync` 开头加 `if (!_groupsVisible) return;` | **已修复（2026-12-19，`fix/m3-review-defects`）**：`HandleMovedIconCoreAsync` 增加 `_groupsVisible` 守卫；`ArrangeGroupIconsCoreAsync` 同步增加守卫；新增隐藏状态移动图标协调器测试 |
| M3-2 | 自动整理靠全量重载兜底排布，无关分组图标跳动 | `AutoOrganizeService.cs:86`、`DesktopOrganizeViewModel.cs:258` | 中 | 改为对受影响分组调 `ArrangeGroupIconsAsync`；同步对齐接口注释与 M3.6 文档表述 | **已修复（2026-12-19）**：协调器新增 `RefreshGroupsAfterExternalChangeAsync` 仅刷新受影响分组面板与排布，ViewModel 自动整理不再调用全量重载；接口注释已对齐；新增协调器测试 |
| M3-3 | 新建分组落点不规避已有分组 | `DesktopOrganizeViewModel.cs:127`、`AutoOrganizeService.cs:111` | 低 | `DefaultGroupInitializer` 增加带重叠规避的落点计算纯函数 | **已修复（2026-12-19）**：新增 `FindNonOverlappingBounds` 纯函数（优先默认候选位，冲突时按默认布局顺序向后 / 回绕寻找空位），两个调用方已改用；新增单元测试 |
| — | 自动整理多行写入无事务 | `AutoOrganizeService.cs:86` | 观察 | 与 M3-2 一并补事务 | 记录（未在本轮处理，后续按 INTERFACES 4.2 补齐） |

---

## 7. 关键文件索引

| 路径 | 内容 |
| --- | --- |
| `src/DesktopOrganizer.Desktop/DesktopItems/DesktopLayoutCoordinator.cs` | 分组数据 ↔ 桌面图标位置双向同步（**缺陷 1 所在**） |
| `src/DesktopOrganizer.Core/Services/AutoOrganizeService.cs` | 自动整理两段式流程（**缺陷 2、3 所在**） |
| `src/DesktopOrganizer.App/ViewModels/DesktopOrganizeViewModel.cs` | 桌面整理页（**缺陷 2、3 所在**） |
| `src/DesktopOrganizer.Core/Services/DefaultGroupInitializer.cs` | 默认分组初始化与布局计算（**缺陷 3 修复落点**） |
| `src/DesktopOrganizer.Core/Services/DesktopFreeSlotFinder.cs` | 折叠图标自由区槽位计算（纯函数） |
| `src/DesktopOrganizer.Core/Services/DesktopGroupService.cs` | 分组 CRUD 与 D-8 重名校验 |
| `src/DesktopOrganizer.Core/Services/DesktopItemClassifier.cs` | 6 类自动分类规则 |
| `src/DesktopOrganizer.Desktop/DesktopHost/WpfDesktopGroupPanelHost.cs` | 方案 A′ 面板宿主、拖动缩放、标题栏菜单 |
| `src/DesktopOrganizer.Desktop/ShellIntegration/ShellFileService.cs` | 打开、定位、重命名、回收站删除 |
| `src/DesktopOrganizer.App/Services/AppThemeManager.cs` | 主题解析与资源画刷替换 |
| `tests/Desktop.Tests/DesktopLayoutCoordinatorTests.cs` | 协调器测试（**缺陷 1 验收需新增用例**） |
| `tests/Core.Tests/AutoOrganizeServiceTests.cs` | 自动整理测试（**缺陷 2 修复后需同步调整**） |

---

## 8. 常用命令

```powershell
# 构建（必须 0 错误 0 新增警告）
dotnet build DesktopOrganizer.slnx

# 全部测试
dotnet test DesktopOrganizer.slnx

# 仅 Core / Desktop 测试
dotnet test tests/Core.Tests/Core.Tests.csproj
dotnet test tests/Desktop.Tests/Desktop.Tests.csproj
```

分支约定见 [README.md](../README.md#开发与-git-协作规范)：修复缺陷建议在 `fix/m3-review-defects` 分支，M4 在 `feature/m4-widgets` 分支开发，验收后合并 `main` 并打标签 `m4-widgets`。
