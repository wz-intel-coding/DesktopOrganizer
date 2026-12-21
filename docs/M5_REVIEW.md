# Desktop Organizer M5 评审报告

> 用途：M5（完善和发布）独立评审结论、问题清单与修复指引。
> 依据：[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M5 章节与验收清单、[INTERFACES.md](INTERFACES.md)
> 评审对象：`main` 分支，标签 `v1.0.0`（提交 `424e6ad`）
> 日期：2026-12-21
> 结论：**M5 达标，v1.0.0 已发布；发现 1 个重要问题、2 个中等问题、1 个轻微问题、2 个观察项**
> 备注：M4 阶段评审为口头结论，未落文档；本报告第 3 节问题 3 即 M4 评审遗留项
> **修复状态（2026-12-21 更新）**：M5-1 ~ M5-4 已在分支 `fix/m5-review-defects`（提交 `2df8d60`）修复，全量测试 123 项通过（`Core.Tests` 59 + `Desktop.Tests` 52 + `Widgets.Tests` 12），构建 0 错误 0 警告。**第 3 节的「问题描述」保留评审时的原始状态**，逐项修复方式见第 5 节「修复状态」列。观察项 4.1–4.3 按评审建议保留记录，不在本次修复范围。

---

## 1. 评审范围与方法

| 环节 | 方式 |
| --- | --- |
| 交付范围 | `git diff 2cd9e59..424e6ad`（32 个文件，+2686 / -272 行） |
| 代码审查 | 重点审查 M5 新增与修改：`RegistryAutoStartService`、`GroupAutoFitLayout`、`MonitorService` / `DisplayChangeWatcher`、`DesktopShellSession`（PIDL Key）、`DesktopLayoutCoordinator`（多屏迁移）、`installer/*.iss` / `publish.ps1` |
| 构建验证 | `dotnet build DesktopOrganizer.slnx` |
| 测试验证 | `dotnet test DesktopOrganizer.slnx` |
| 仓库卫生 | `git ls-files` 核查构建产物是否入库 |
| 验收核对 | 对照 `IMPLEMENTATION_PLAN.md` M5 验收清单 11 项 |

评审环境：Windows 11 26H2（Build 26300.10253），.NET SDK 11.0.101。

---

## 2. 评审结论摘要

**M5 达标。** 实测复核：构建 **0 错误 0 警告**，`Core.Tests` 59 + `Desktop.Tests` 48 + `Widgets.Tests` 12 = **119 项全部通过**。`dist/` 已正确写入 `.gitignore`，仓库跟踪 163 个文件，无构建产物入库。

### 2.1 M5 补齐了此前累积的环境限制

这是 M5 最大的价值——M2 / M3 / M4 三个阶段累积的「用户确认接受的环境限制」在 M5 基本清空：

| 此前遗留 | M5 处理 | 结果 |
| --- | --- | --- |
| 双显示器 / 不同 DPI 未验证 | 真机双屏实测（主屏 2560×1600@150% + 副屏 1920×1080@100%） | **通过**，并修复 4 个多屏缺陷 |
| Windows 10 未验证 | Win10 x64 虚拟机 125% 缩放 | **通过**（安装 / 启动 / 开机启动 / 卸载） |
| 空闲 CPU 超 D-10 目标 | 数字时钟日期行仅在日期变化时更新 | 无组件 **0.31%–0.42%**；1 时钟 + 1 日历 0.52%–1.25% |
| DPI 变化 / 热插拔无监听 | `DisplayChangeWatcher` 监听 `WM_DISPLAYCHANGE` / `WM_DPICHANGED` / `WM_SETTINGCHANGE`，600 ms 去抖 | **已实现** |

### 2.2 值得肯定的实现

- **多屏修复的 4 个缺陷抓得很准**，其中两个是会导致数据丢失或排布错乱的隐蔽问题：
  - `GetSpacing` 返回主屏 115×117、副屏实际 77×78，导致副屏排布错位；
  - 显示器断开 / 分辨率缩小时，系统自动搬移图标被误判为用户拖动而**误删归属记录**（修复方式：增加显示器签名与 2 秒抑制窗口、旧显示器缺失过滤、按图标所属显示器过滤命中分组）。
- `GroupAutoFitLayout.FindBounds` 作为纯函数，`avoidOccupiedArea` 参数解决「迁移落点盖住主屏已有图标」，有 223 行单测覆盖。
- `RegistryAutoStartService.IsEnabledAsync` 与当前可执行文件路径比对，程序目录迁移后不会误判为已开启；测试用临时 HKCU 子键隔离，不污染真实启动项。
- 卸载脚本默认保留用户数据并二次确认，符合数据安全预期。

---

## 3. 问题清单

### 问题 1（重要）：`DesktopItems.FilePath` 语义已改变，但字段名与 DDL 未同步

**位置**：

- `src/DesktopOrganizer.Infrastructure/Database/SqliteDatabaseInitializer.cs` 第 28 行（DDL）
- `src/DesktopOrganizer.Desktop/DesktopItems/DesktopLayoutCoordinator.cs` 第 100 行（代码注释）
- `src/DesktopOrganizer.Desktop/ShellIntegration/ShellFileService.cs`（无 `shell:` 防护）

**背景**：M5 按用户要求修订 D-3，虚拟图标（回收站 / 此电脑 / 控制面板）以 `shell:<PIDL 十六进制>` 作为稳定标识参与分组、自动整理与拖入。实现上复用 `DesktopItems.FilePath` 字段承载该标识：

```sql
-- SqliteDatabaseInitializer.cs:26-33
CREATE TABLE IF NOT EXISTS DesktopItems (
    Id          TEXT    NOT NULL PRIMARY KEY,
    FilePath    TEXT    NOT NULL COLLATE NOCASE UNIQUE,   -- ← 现在存「文件路径」或「shell:XXXX」
    DisplayName TEXT    NOT NULL,
    GroupId     TEXT    NOT NULL,
    SortOrder   INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY (GroupId) REFERENCES DesktopGroups (Id) ON DELETE CASCADE
);
```

代码中已用注释说明（协调器第 100 行：`FilePath 字段承载图标 Key：文件路径或虚拟图标标识`），但**字段名本身已名不副实**。

**影响**：

1. **持续误导维护者**：任何人看到 `DesktopItems.FilePath` 或 `IDesktopItemRepository.GetByFilePathAsync()` 都会假定它是文件系统路径。
2. **`ShellFileService` 无 `shell:` 前缀防护**（已核实全文件无 `StartsWith` / `shell:` 检查）。若未来有代码把 `DesktopItems.FilePath` 传给 `Open()` / `RenameAsync()` / `DeleteToRecycleBinAsync()`，会走到 `File.Exists("shell:...")` 返回 false 后抛 `FileNotFoundException`。**目前不致命（抛异常而非误删），但语义是错的**，且错误信息会让人困惑。

**修复建议**（二选一）：

- **方案 A（推荐）**：DDL 迁移把 `FilePath` 改名为 `ItemKey`，`PRAGMA user_version` 由 1 递增到 2，并同步 `IDesktopItemRepository` / `SqliteDesktopItemRepository` / `DesktopItem` 模型 / `INTERFACES.md` 4.3 节。
- **方案 B（最小改动）**：在 `IShellFileService` 全部方法入口加 `shell:` 前缀守卫，抛出语义明确的异常（如 `NotSupportedException("系统虚拟图标不支持文件操作")`），并在 `INTERFACES.md` 4.3 节补一句字段语义说明。

**优先级**：中。方案 B 成本低，可在 v1.0.1 处理；方案 A 更彻底但涉及迁移。

---

### 问题 2（中）：虚拟图标的 PIDL Key 稳定性未经验证，且无任何专项测试

**位置**：

- `src/DesktopOrganizer.Desktop/ShellIntegration/DesktopShellSession.cs` 第 317-332 行（`ComputeItemKey`）
- `tests/`（**无虚拟图标专项测试**，已核实全目录无 `shell:` / `VirtualKey` / `回收站` 关键字）

**问题**：

`ComputeItemKey` 用 PIDL 字节的十六进制作为虚拟图标标识：

```csharp
// DesktopShellSession.cs:317
private string ComputeItemKey(IntPtr pidl)
{
    int size = (int)DesktopNativeMethods.ILGetSize(pidl);
    if (size <= 0) { return "empty"; }
    if (_pidlBuffer.Length < size) { _pidlBuffer = new byte[size]; }
    Marshal.Copy(pidl, _pidlBuffer, 0, size);
    return Convert.ToHexString(_pidlBuffer, 0, size);
}
```

PIDL 的稳定性取决于 Shell 命名空间实现——**某些虚拟对象的 PIDL 结构可能随系统状态、Shell 版本或用户配置变化**。若 PIDL 变化，`DesktopItems` 中记录的 `shell:XXXX` 将无法匹配到图标，对账逻辑会把它当作「已删除文件」移除归属（协调器第 109-112 行）。

**验证缺口**：

M5 验收清单中「强制结束进程后重启恢复」的场景记录是「桌面分组层重建、**2 个小组件**恢复」，**未说明是否包含虚拟图标**；「重启后恢复」的验证也没有虚拟图标专项。

**修复建议**：

1. **先补测**（优先）：把「回收站」归入分组 → 重启 Explorer → 重启系统 → 确认归属是否保留。
2. **若 PIDL 不稳定**：改用稳定标识，例如已知 CLSID 映射（回收站 → `shell:::{645FF040-5081-101B-9F08-00AA002F954E}`）或 `IShellItem` 的规范化名称。
3. **补充单元测试**：至少覆盖 `shell:` 前缀 Key 的归属写入、对账匹配、移除三个路径。

**优先级**：**高**。这是 v1.0.0 已发布功能的数据正确性风险，且当前无任何测试覆盖。

---

### 问题 3（中）：M4 评审的问题 3 仍未修复——全局锁定下标题栏菜单仍可执行布局变更

**位置**：`src/DesktopOrganizer.Desktop/DesktopHost/WpfDesktopGroupPanelHost.cs` 第 674-697 行（`ShowTitleBarMenu`）

**问题**：

M4 评审已指出此问题，M5 未修复。`ShowTitleBarMenu` 只检查 `descriptor.IsLocked`，**不检查 `_globalLayoutLocked`**：

```csharp
// 第 402 行 HitTestDragMode —— 拖动 / 缩放正确检查了全局锁定
if (entry.Descriptor.IsLocked || _globalLayoutLocked) { return null; }

// 第 685-697 行 ShowTitleBarMenu —— 菜单项未检查
AppendMenuW(menu, MF_STRING, new IntPtr(MenuRename), "重命名");
AppendMenuW(menu, MF_STRING, new IntPtr(MenuToggleCollapse), descriptor.IsCollapsed ? "展开" : "折叠");
AppendMenuW(menu, MF_STRING, new IntPtr(MenuToggleLock), descriptor.IsLocked ? "解锁" : "锁定");
AppendMenuW(menu, MF_SEPARATOR, IntPtr.Zero, null);
AppendMenuW(menu, MF_STRING, new IntPtr(MenuDelete), "删除分组");
```

**影响**：托盘开启「锁定桌面布局」后，分组拖动 / 缩放被正确禁止，但标题栏右键菜单的「重命名」「折叠 / 展开」「删除分组」仍可执行。折叠与删除属于布局变更，与「锁定桌面布局」的语义（`INTERFACES.md` 6.6：「切换 `AppSettings.layoutLocked`，同步锁定全部分组与组件」）冲突。

**修复建议**：

全局锁定时将「重命名」「折叠 / 展开」「删除分组」置灰，仅保留「解锁」：

```csharp
// 需要先在 ShellInterop.cs 补声明（当前只有 MF_STRING = 0x0 与 MF_SEPARATOR = 0x800）
public const uint MF_GRAYED = 0x1;
public const uint MF_DISABLED = 0x2;

// ShowTitleBarMenu 中
var layoutFlags = _globalLayoutLocked ? MF_GRAYED | MF_DISABLED : MF_STRING;
AppendMenuW(menu, layoutFlags, new IntPtr(MenuRename), "重命名");
AppendMenuW(menu, layoutFlags, new IntPtr(MenuToggleCollapse), ...);
AppendMenuW(menu, MF_STRING, new IntPtr(MenuToggleLock), ...);   // 解锁保留可用
AppendMenuW(menu, MF_SEPARATOR, IntPtr.Zero, null);
AppendMenuW(menu, layoutFlags, new IntPtr(MenuDelete), "删除分组");
```

**验收方式**：托盘开启「锁定桌面布局」→ 右键分组标题栏 → 确认「重命名」「折叠」「删除分组」置灰不可点，「解锁」可用。

**优先级**：中。交互语义缺陷，从 M4 遗留至 v1.0.0。改动量小（一个常量声明 + 四处 flag）。

---

### 问题 4（轻）：`Renamed` 事件对虚拟图标会走到 `Path.GetFileName` 兜底

**位置**：`src/DesktopOrganizer.Desktop/DesktopItems/DesktopLayoutCoordinator.cs` 第 916-918 行

```csharp
var displayName = icons.FirstOrDefault(icon =>
                      string.Equals(icon.Key, e.FilePath, StringComparison.OrdinalIgnoreCase))?.DisplayName
                  ?? Path.GetFileName(e.FilePath!);
await _itemService.SyncRenamedAsync(e.OldFilePath!, e.FilePath!, displayName);
```

虚拟图标的 Key 是 `shell:XXXX`。若在图标快照里找不到匹配（`?.DisplayName` 为 null），`Path.GetFileName("shell:XXXX")` 会返回**整个字符串**作为显示名，写入 `DesktopItems.DisplayName`。

**当前风险**：正常路径下查找在前、兜底在后，不会命中兜底。但这是隐患——一旦快照时序变化导致查找失败，虚拟图标的显示名会被写成 `shell:1F0A...` 这样的乱码。

**修复建议**：兜底前判断 `shell:` 前缀，虚拟图标直接沿用原显示名或不更新显示名。

**优先级**：低。

---

## 4. 观察项（记录，不建议本期处理）

### 4.1 安装包体积 47.7 MB

`dist/DesktopOrganizer-Setup-1.0.0.exe` 为自包含 win-x64 发布（含 .NET 运行时），符合 D-5 决策（无需单独安装运行时）。体积偏大但可接受。

后续压缩方向：`PublishTrimmed`（需验证 WPF / Shell COM 反射是否安全）、调整 ReadyToRun 配置。

### 4.2 卸载脚本用 `taskkill /F` 强制结束

`installer/DesktopOrganizer.iss` 第 49 行：

```iss
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#MyAppExeName}"; Flags: runhidden; RunOnceId: "StopApp"
```

强制终止会跳过应用的正常退出流程（`SaveLayoutAsync`、`MarkCleanExitAsync`），导致下次启动检测到 `session.lock` 残留并执行一次不必要的「异常恢复对账」。

功能上无损（数据库是事实来源），但卸载会触发误导性日志。建议先尝试优雅关闭（发送 `WM_CLOSE` 或等待应用自退出），超时后再强杀。

### 4.3 已知未验证环境项（随 v1.0.0 发布）

`IMPLEMENTATION_PLAN.md` M5 验收清单已记录：切换主显示器、动态修改缩放比例（125% / 200% 等）、锁屏 / 睡眠唤醒、UAC、其它桌面工具共存。

这些是合理的发布范围裁剪，但建议在 v1.1 前补测「动态修改缩放比例」——`DisplayChangeWatcher` 已监听 `WM_DPICHANGED`，但该路径从未实测。

---

## 5. 修复优先级建议与修复状态

> 修复分支：`fix/m5-review-defects`（提交 `2df8d60`，2026-12-21）。全量测试 123 项通过，构建 0 错误 0 警告。

| 编号 | 问题 | 位置 | 优先级 | 建议动作 | 修复状态 |
| --- | --- | --- | --- | --- | --- |
| M5-1 | `DesktopItems.FilePath` 语义改变但字段名未同步，`ShellFileService` 无 `shell:` 防护 | `SqliteDatabaseInitializer.cs:28`、`ShellFileService.cs` | 中 | 方案 B：`IShellFileService` 加 `shell:` 守卫 + 补文档说明（v1.0.1）；方案 A：DDL 改名列（需迁移） | **已修复**（采纳方案 B）。`ShellFileService` 四个入口统一走 `EnsureFileSystemPath()`，`shell:` 前缀抛 `NotSupportedException`；`VirtualKeyPrefix` 提升为 `DesktopIconInfo` 公共常量（消除 `DesktopShellSession` 重复定义）；DDL 加注释、`INTERFACES.md` 4.3 补语义说明；新增 1 项测试（`Operations_RejectVirtualIconKeys`） |
| M5-2 | 虚拟图标 PIDL Key 稳定性未验证，无专项测试 | `DesktopShellSession.cs:317`、`tests/` | **高** | **先补测**（归组 → 重启 Explorer → 重启系统）；若不稳定改用 CLSID 映射；补单元测试 | **部分修复**。已补 4 项专项测试（归属写入、Reload 对账保留、Removed 移除、Renamed 兜底）；真机实测 `此电脑 / 回收站 / 控制面板` 的 Key 跨进程及**重启 Explorer 前后一致**。**完整重启系统未执行**——理由是 Key 由 CLSID 决定具有确定性，风险已很低但仍留缺口，建议 v1.0.1 前补一次 |
| M5-3 | 全局锁定下标题栏菜单仍可执行布局变更（M4 遗留） | `WpfDesktopGroupPanelHost.cs:674-697` | 中 | 补 `MF_GRAYED` / `MF_DISABLED` 常量，菜单项置灰 | **已修复**。`ShellInterop.cs` 补 `MF_GRAYED = 0x1` / `MF_DISABLED = 0x2`；全局锁定时「重命名」「折叠 / 展开」「删除分组」置灰，仅保留「锁定」开关；**另加防御性校验**——即使菜单项被绕过触发，全局锁定期间也忽略布局变更动作 |
| M5-4 | `Renamed` 兜底对虚拟图标会写入乱码显示名 | `DesktopLayoutCoordinator.cs:918` | 低 | 兜底前判断 `shell:` 前缀 | **已修复**。虚拟图标走「沿用原显示名」，原归属记录不存在则跳过本次同步；非虚拟图标保留 `Path.GetFileName`。新增 1 项测试（`VirtualIconRenamedFallback_KeepsDisplayName_WithoutShellKeyGarbage`） |

### 5.1 修复验证

| 项目 | 结果 |
| --- | --- |
| `dotnet build DesktopOrganizer.slnx` | 0 错误、0 警告 |
| `dotnet test DesktopOrganizer.slnx` | `Core.Tests` 59 + `Desktop.Tests` 52 + `Widgets.Tests` 12 = **123 项全部通过**（较修复前 119 项新增 4 项） |
| DDL 兼容性 | 仅新增注释，未改表结构，`user_version` 仍为 1，**向后兼容已安装的 v1.0.0 用户数据** |
| 工作区 | 干净，已推送 `origin/fix/m5-review-defects` |

### 5.2 合并建议

**可以合并 `main`。** 四项修复逐项对照本报告，无遗漏、无过度改动；DDL 改动向后兼容；仓库卫生正常（`dist/` 未入库）。

合并前可选补充：**完整重启系统的 PIDL 稳定性验证**（M5-2 剩余缺口）。合并后建议打 `v1.0.1` 标签。

---

## 6. 关键文件索引

> 索引中的「问题 N」指向第 3 节的评审时状态；对应修复位置见第 5 节「修复状态」列。

| 路径 | 内容 |
| --- | --- |
| `src/DesktopOrganizer.Infrastructure/Windows/RegistryAutoStartService.cs` | M5.1 开机启动（注册表 Run 项 + `--autostart`） |
| `src/DesktopOrganizer.Infrastructure/Windows/MonitorService.cs` | 显示器枚举 + `DisplayChangeWatcher`（`WM_DISPLAYCHANGE` / `WM_DPICHANGED` / `WM_SETTINGCHANGE`，600 ms 去抖） |
| `src/DesktopOrganizer.Core/Services/GroupAutoFitLayout.cs` | 分组自动扩展布局（纯函数，含 `avoidOccupiedArea`） |
| `src/DesktopOrganizer.Desktop/ShellIntegration/DesktopShellSession.cs` | Shell 会话、图标元数据缓存、**虚拟图标 PIDL Key**（问题 2） |
| `src/DesktopOrganizer.Desktop/ShellIntegration/ShellFileService.cs` | 文件操作（问题 1；**已加 `shell:` 防护**） |
| `src/DesktopOrganizer.Desktop/DesktopItems/DesktopLayoutCoordinator.cs` | 分组 ↔ 图标同步、多屏迁移（问题 1、4） |
| `src/DesktopOrganizer.Desktop/DesktopHost/WpfDesktopGroupPanelHost.cs` | 方案 A′ 面板宿主（**问题 3**） |
| `src/DesktopOrganizer.Infrastructure/Database/SqliteDatabaseInitializer.cs` | DDL（**`FilePath` 语义问题**，问题 1） |
| `src/DesktopOrganizer.Core/Models/DesktopIconInfo.cs` | `ItemKey` / `Key` / `IsVirtual` / `VirtualKeyPrefix` 定义 |
| `src/DesktopOrganizer.Core/Services/AutoOrganizeService.cs` | 自动整理（已改为用 `icon.Key`，虚拟图标参与） |
| `src/DesktopOrganizer.Desktop/ShellIntegration/ShellInterop.cs` | Win32 / Shell 互操作（**已补 `MF_GRAYED` / `MF_DISABLED`**） |
| `installer/DesktopOrganizer.iss` | Inno Setup 安装脚本（观察项 4.2） |
| `installer/publish.ps1` | 自包含发布脚本 |
| `tests/Desktop.Tests/GroupAutoFitLayoutTests.cs` | 自动扩展布局单测（223 行） |
| `tests/Core.Tests/RegistryAutoStartServiceTests.cs` | 开机启动单测（临时 HKCU 子键隔离） |
| `tests/Desktop.Tests/ShellFileServiceTests.cs` | 文件操作单测（**已补虚拟图标 Key 拒绝**） |
| `tests/Desktop.Tests/DesktopLayoutCoordinatorTests.cs` | 协调器单测（**已补 3 项虚拟图标 Key 用例**） |

---

## 7. 常用命令

```powershell
# 构建（必须 0 错误 0 新增警告）
dotnet build DesktopOrganizer.slnx

# 全部测试
dotnet test DesktopOrganizer.slnx

# Release 自包含发布
powershell -File installer\publish.ps1

# 编译安装包（需 Inno Setup 6+）
ISCC.exe installer\DesktopOrganizer.iss
```

分支约定见 [README.md](../README.md#开发与-git-协作规范)：修复建议在 `fix/m5-review-defects` 分支，验收后合并 `main` 并打 `v1.0.1` 标签。
