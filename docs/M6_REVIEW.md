# Desktop Organizer M6 评审报告

> 用途：M6（壁纸扩展）独立评审结论、问题清单与修复指引。
> 依据：[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) M6 章节与验收标准、[INTERFACES.md](INTERFACES.md)、[README.md](../README.md) 范围约束
> 评审对象：`main` 分支，标签 `v1.1.0`（提交 `280689a`）
> 日期：2026-12-21
> 结论：**M6.1 / M6.2 达标，v1.1.0 已发布；发现 3 个中等问题、1 个轻微问题、2 个观察项；M6.3 存在一个需先解决的前置障碍**
> **修复状态（2026-12-21 更新）**：M6-1 ~ M6-4 已在分支 `fix/m6-review-defects` 修复，全量测试 150 项通过（`Core.Tests` 59 + `Desktop.Tests` 52 + `Wallpapers.Tests` 27 + `Widgets.Tests` 12），构建 0 错误 0 警告。修复已合并 `main`，打附注标签 `v1.1.1` 并创建 GitHub Release（附 `DesktopOrganizer-Setup-1.1.1.exe`）。**第 3 节的「问题描述」保留评审时的原始状态**，逐项修复方式见第 6 节「修复状态」列。观察项 4.1–4.2 按评审建议保留记录，不在本次修复范围；第 5 节 M6.3 前置障碍（`WS_EX_NOACTIVATE`）待 M6.3 开工前决策。

---

## 1. 评审范围与方法

| 环节 | 方式 |
| --- | --- |
| 交付范围 | `git diff dd5fa07..280689a`（31 个文件，+2980 / -19 行） |
| 代码审查 | 逐文件阅读 `DesktopOrganizer.Wallpapers` 全部 8 个源文件、`WallpapersViewModel` / `WallpapersView`、`App.xaml.cs` 壁纸接入、`AppPaths` 路径扩展 |
| 构建验证 | `dotnet build DesktopOrganizer.slnx` |
| 测试验证 | `dotnet test DesktopOrganizer.slnx` |
| 范围核对 | 对照 `README.md`「第一版明确不做的功能」与「后续扩展（V1 仅预留接口）」 |
| 验收核对 | 对照 `IMPLEMENTATION_PLAN.md` M6 验收标准 |

评审环境：Windows 11 26H2（Build 26300.10253），.NET SDK 11.0.101。

---

## 2. 评审结论摘要

**M6.1 / M6.2 达标。** 实测复核：构建 **0 错误 0 警告**，新增 `Wallpapers.Tests` 25 项，全量 `Core.Tests` 59 + `Desktop.Tests` 52 + `Wallpapers.Tests` 25 + `Widgets.Tests` 12 = **148 项全部通过**。

### 2.1 范围边界守得住

`README.md` 的「第一版明确不做的功能」包含 **Wallpaper Engine 渲染引擎**。M6.2 的实现严格遵守了这条：

| 做法 | 评价 |
| --- | --- |
| Wallpaper Engine 只调官方命令行 `wallpaper64.exe -control openWallpaper -file "<project.json>"` | 播放完全交给外部引擎，**软件自身不渲染** |
| `WallpaperEngineScanner` 注释明确「只解析索引与元数据，不解析渲染 Scene / `.pkg`」 | 与计划的技术边界表一致 |
| 未引入壁纸商店、联网下载 | 符合「不做壁纸商店」 |

### 2.2 值得肯定的实现

| 做法 | 评价 |
| --- | --- |
| 官方 `IDesktopWallpaper` COM + `SystemParametersInfo` 回退 | 符合计划，且**回退路径**保证静态壁纸总能设置成功 |
| `ProcessStartInfo.ArgumentList` 传参（非字符串拼接） | 避免命令行注入，路径含空格也安全 |
| `DdwThemeParser.ExtractEntry` 先写 `.tmp` 再 `File.Move` | 避免半成品文件 |
| 预览图 `DecodePixelWidth = 240` + `BitmapCacheOption.OnLoad` + `Freeze()` | 95 个资源不爆内存 |
| `DdwWallpaperProvider.RemoveCore` 保留已应用的 `active` 缓存 | 避免删除主题后当前壁纸引用失效 |
| `DdwTimeSelector` / `DdwThemeParser` 抽为纯函数 | 25 项测试覆盖时段边界、回退、无效包 |
| `WallpapersViewModel.OnManagerStateChanged` 用 `Dispatcher.BeginInvoke` | 正确处理了 `WallpaperManager` 注释声明的「可能在后台线程触发」 |
| `RegistryAutoStartService` 同款的路径比对思路用于 Steam 库定位 | 兼容多 Steam 库（`libraryfolders.vdf`） |

### 2.3 实测记录扎实

`IMPLEMENTATION_PLAN.md` M6 实现记录显示真实验证覆盖：

- 3 个真实 DDW 主题（`Big Sur #1` 平铺、`Dynamic 7` 子文件夹、`Peak` 解压文件夹）
- 95 个本地 Wallpaper Engine 创意工坊资源
- 验证了「本地壁纸库与 Steam 库同 Id 时本地优先覆盖」
- 验证了应用后 Windows 实际桌面壁纸切换、状态文件保存、重启自动恢复

---

## 3. 问题清单

### 问题 1（中）：`WallpaperEngineScanner` 预览图路径未做越界校验

**位置**：`src/DesktopOrganizer.Wallpapers/WallpaperEngine/WallpaperEngineScanner.cs` 第 176-179 行

```csharp
var previewName = ReadString(root, "preview");
var previewPath = string.IsNullOrWhiteSpace(previewName)
    ? null
    : Path.Combine(directory, previewName);
if (!string.IsNullOrWhiteSpace(previewPath) && !File.Exists(previewPath))
{
    previewPath = null;
}
```

**问题**：

`previewName` 来自**第三方创意工坊的 `project.json`**，未做任何校验就参与路径拼接。若 `preview` 字段是 `..\..\..\Windows\System32\...` 之类的相对越界路径，或直接是绝对路径：

- 相对越界：`Path.Combine(directory, "..\\..\\x.jpg")` 会生成越界路径，`File.Exists` 判定存在后即被采用；
- 绝对路径：`Path.Combine` 会**直接采纳绝对路径**，丢弃 `directory` 前缀。

**影响**：

仅作为预览图加载（`BitmapImage`），不执行、不上传，风险等级低。但这是一个**读取任意本地图片文件**的路径，而创意工坊内容属于不可信输入。

**修复建议**：

拼接后归一化并校验是否仍在资源目录内：

```csharp
var previewPath = string.IsNullOrWhiteSpace(previewName) ? null : Path.Combine(directory, previewName);
if (!string.IsNullOrWhiteSpace(previewPath))
{
    try
    {
        var fullPath = Path.GetFullPath(previewPath);
        var rootPath = Path.GetFullPath(directory);
        // 校验预览图仍位于该资源目录内，拒绝越界与绝对路径
        if (!fullPath.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(fullPath))
        {
            previewPath = null;
        }
        else
        {
            previewPath = fullPath;
        }
    }
    catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
    {
        previewPath = null;
    }
}
```

**验收方式**：在测试用 `project.json` 中写入 `preview` 为 `..\..\outside.jpg` 与绝对路径，断言扫描结果中 `PreviewPath` 为 `null` 且不抛异常。

**优先级**：中。建议 v1.1.1 修复——处理的是不可信输入，虽风险低但属于应做的输入校验。

---

### 问题 2（中）：`IWallpaperProvider` 接口注释与实际状态矛盾

**位置**：`src/DesktopOrganizer.Wallpapers/Abstractions/IWallpaperProvider.cs` 第 32 行

```csharp
/// <summary>壁纸提供者（原方案要求提前预留的 WallpaperProvider 接口）。V1 不注册、不启用。</summary>
public interface IWallpaperProvider
```

**问题**：

M6 已在 `App.xaml.cs` 第 240-251 行注册 `DdwWallpaperProvider` 与 `WallpaperEngineProvider`，并接入主窗口「壁纸」页。接口注释仍写「V1 不注册、不启用」，与实现矛盾。

同时 `NullWallpaperProvider`（`Abstractions/NullWallpaperProvider.cs`）已**无人使用**——全仓库仅剩定义文件本身，无任何引用。

**修复建议**：

- 更新接口注释为当前状态，例如「壁纸提供者：DDW 动态壁纸与 Wallpaper Engine 本地资源，M6 起注册启用」；
- `NullWallpaperProvider` 若无测试引用可删除；若保留作为未来「禁用壁纸模块」的开关实现，需补注释说明用途。

**优先级**：中。文档准确性问题，会误导后续维护者以为壁纸模块未启用。

---

### 问题 3（中）：`WallpaperManager.Dispose()` 未清理 `StateChanged` 订阅者

**位置**：`src/DesktopOrganizer.Wallpapers/WallpaperManager.cs` 第 190-203 行

```csharp
public void Dispose()
{
    lock (_sync)
    {
        if (_disposed) { return; }
        _disposed = true;
        _ddwTimer?.Dispose();
        _ddwTimer = null;
    }
}
```

**问题**：

`Dispose()` 只释放定时器，**未清理 `StateChanged` 事件订阅者**。

**当前风险**：`App.xaml.cs` 第 91 行调用 `_wallpaperManager?.Dispose()`，其生命周期与 App 一致，且 `WallpapersViewModel` 在整个 App 生命周期内只创建一次，**暂无实际泄漏**。

**潜在风险**：若未来 `WallpapersViewModel` 需要重建（例如主题切换重建视图、设置页刷新），旧 ViewModel 仍持有 `WallpaperManager` 的引用，`StateChanged` 会继续回调已废弃的实例。

**修复建议**：

```csharp
public void Dispose()
{
    lock (_sync)
    {
        if (_disposed) { return; }
        _disposed = true;
        _ddwTimer?.Dispose();
        _ddwTimer = null;
        StateChanged = null;   // 清理订阅者
    }
}
```

同时建议 `WallpapersViewModel` 实现 `IDisposable`，在 `Dispose()` 中执行 `_manager.StateChanged -= OnManagerStateChanged`。

**优先级**：中。当前无实际影响，属防御性改进。

---

### 问题 4（轻）：DDW 使用固定时段窗口，未按地理位置计算

**位置**：`src/DesktopOrganizer.Wallpapers/DDW/DdwTimeSelector.cs` 第 21-32 行

代码注释已明确说明：

> 不依赖定位 / 经纬度，使用固定本地时间窗口：日出 06:00–08:59、白天 09:00–16:59、日落 17:00–18:59、夜间 19:00–05:59

**问题**：

真实的 WinDynamicDesktop 会按地理位置计算日出日落时间。固定窗口是**合理的简化**（V1 不做定位、不联网），文档也写明了。

但用户若习惯 WinDynamicDesktop 的行为，可能反馈「日落时间不对」。

**修复建议**：在壁纸页的 DDW 主题描述或页面说明中标注「使用固定时段，不按地理位置计算」，提前消除误解。

**优先级**：低。属预期行为，补充说明即可。

---

## 4. 观察项（记录，不建议本期处理）

### 4.1 `DdwThemeParser` 对异常元数据不做去重与排序

**位置**：`src/DesktopOrganizer.Wallpapers/DDW/DdwThemeParser.cs` 第 124-144 行

```csharp
foreach (var item in value.EnumerateArray())
{
    if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var number)) { continue; }
    var expectedName = pattern.Replace("*", number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    slots.Add(new DdwImageSlot(number, ResolveRequired(expectedName)));
}
```

`ReadSlots` 按数组原始顺序生成槽位，**不做去重与排序**。若元数据中 `dayImageList` 存在重复编号或乱序，会产生重复图片条目或切换顺序错乱。

实测的真实主题（`Big Sur #1` 等）都是规范的，测试也覆盖了常规情况。**异常元数据未做防御**。

**建议**：后续可加「重复编号去重 + 按编号升序排序」，并在解析失败时记录警告。不阻塞当前发布。

### 4.2 `RemoveCore` 的目录删除为递归删除

**位置**：`src/DesktopOrganizer.Wallpapers/DDW/DdwWallpaperProvider.cs` 第 215-219 行

```csharp
else if (Directory.Exists(item.SourcePath) &&
         !string.Equals(Path.GetFullPath(item.SourcePath), Path.GetFullPath(_libraryDirectory), StringComparison.OrdinalIgnoreCase))
{
    Directory.Delete(item.SourcePath, recursive: true);
}
```

已防护「删除壁纸库根目录」——**这个守卫是必要的**。但 `item.SourcePath` 若指向库内子文件夹（解压主题），`recursive: true` 会删除整个文件夹。

同时 `App.xaml.cs` 第 443-451 行的删除确认框**只显示主题名称，不显示完整路径**：

```csharp
$"确定要删除 DDW 主题「{name}」吗？\n\n仅删除软件壁纸库中的主题文件或文件夹，不会修改系统当前桌面壁纸。"
```

若用户误把多个主题放在同一文件夹下，删除一个会连带删除其他，且确认框不足以让用户察觉。

**建议**：确认框中补充完整路径，让用户明确知道删除范围。属体验改进。

---

## 5. M6.3 的前置障碍（重要）

`IMPLEMENTATION_PLAN.md` M6.3 计划是「便签、待办事项等组件按 `IDesktopWidget` 统一接口接入 `Widgets/WidgetManager`，不修改组件管理系统架构」。

**但存在一个必须先解决的矛盾**：

`WidgetWindow`（`src/DesktopOrganizer.Widgets/WidgetHost/WidgetWindow.cs` 第 107-109 行）为所有小组件统一设置了：

```csharp
long exStyle = NativeMethods.GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
exStyle |= WsExToolWindow | WsExNoActivate;
NativeMethods.SetWindowLongPtrW(hwnd, GwlExStyle, new IntPtr(exStyle));
```

其中 **`WS_EX_NOACTIVATE` 使窗口无法获得键盘焦点**。

**影响**：

- 数字时钟、模拟时钟、日历**不需要文本输入**，所以现有三个组件正常工作；
- **便签 / 待办事项必须能输入文字**，在 `WS_EX_NOACTIVATE` 下输入框无法获得焦点，用户会发现「点进去打不了字」。

**M6.3 开工前需要决策**：

| 方案 | 说明 | 代价 |
| --- | --- | --- |
| A | 为需要输入的组件增加「可激活」窗口模式（去掉 `WS_EX_NOACTIVATE`） | 需修改 `WidgetWindow`，可能影响现有三个组件的「不抢焦点」行为 |
| B | 点击便签 / 待办后弹出独立的可激活编辑窗口，桌面组件本身保持只读展示 | 不动 `WidgetWindow`，但交互多一步 |
| C | 保持 `WS_EX_NOACTIVATE`，改用全局快捷键唤起输入 | 交互成本高，用户体验差 |

**建议**：优先评估方案 B——不动现有组件宿主（避免回归风险），编辑用独立窗口。若选方案 A，需完整回归 M4 的三个组件。

**这不是 M6.1 / M6.2 的问题**，但会阻塞 M6.3，建议在 M6.3 开工前确认方向。

---

## 6. 修复优先级建议与修复状态

> 修复分支：`fix/m6-review-defects`（2026-12-21）。全量测试 150 项通过，构建 0 错误 0 警告。

| 编号 | 问题 | 位置 | 优先级 | 建议动作 | 修复状态 |
| --- | --- | --- | --- | --- | --- |
| M6-1 | 预览图路径未做越界校验（不可信输入） | `WallpaperEngineScanner.cs:176-179` | 中 | 归一化后校验是否仍在资源目录内；补越界用例测试 | **已修复**。新增 `ResolvePreviewPath`：`Path.GetFullPath` 归一化后校验路径以资源目录为前缀（拒绝相对越界与绝对路径），非法或不存在则返回 `null`；新增 1 项测试（`Scan_RejectsPreviewPathOutsideResourceDirectory`，覆盖相对越界、绝对路径与合法子目录相对路径） |
| M6-2 | `IWallpaperProvider` 注释与实际状态矛盾，`NullWallpaperProvider` 已无人使用 | `IWallpaperProvider.cs:32`、`NullWallpaperProvider.cs` | 中 | 更新注释；决定删除或保留空实现 | **已修复**。接口注释更新为「M6 起由 DDW 动态壁纸与 Wallpaper Engine 本地资源实现并注册到运行时」；`NullWallpaperProvider` 确认无代码与测试引用后删除；同步修正 `INTERFACES.md` 相关说明 |
| M6-3 | `Dispose()` 未清理 `StateChanged` 订阅者 | `WallpaperManager.cs:190-203` | 中 | `Dispose()` 中置 `StateChanged = null`；`WallpapersViewModel` 实现 `IDisposable` | **已修复**。`WallpaperManager.Dispose()` 在锁内置 `StateChanged = null`；`WallpapersViewModel` 实现 `IDisposable` 并在 `Dispose()` 中取消订阅；`App.xaml.cs` 三处退出路径均在释放管理器前释放 ViewModel；新增 1 项测试（`Dispose_ClearsStateChangedSubscribers`） |
| M6-4 | DDW 固定时段未在 UI 说明 | `DdwTimeSelector.cs:21-32` | 低 | 壁纸页补充「使用固定时段，不按地理位置计算」说明 | **已修复**。`WallpapersView.xaml` 页头说明补充「使用固定时段，不按地理位置计算真实日出日落」 |
| — | 异常元数据不去重排序 | `DdwThemeParser.cs:124-144` | 观察 | 后续加去重 + 排序 + 警告 | 按评审建议保留记录，不在本次修复范围 |
| — | 递归删除文件夹且确认框不显示路径 | `DdwWallpaperProvider.cs:215-219`、`App.xaml.cs:443-451` | 观察 | 确认框补充完整路径 | 按评审建议保留记录，不在本次修复范围 |

### 6.1 修复验证

| 项目 | 结果 |
| --- | --- |
| `dotnet build DesktopOrganizer.slnx` | 0 错误、0 警告 |
| `dotnet test DesktopOrganizer.slnx` | `Core.Tests` 59 + `Desktop.Tests` 52 + `Wallpapers.Tests` 27 + `Widgets.Tests` 12 = **150 项全部通过**（较修复前 148 项新增 2 项） |
| 兼容性 | 仅内部实现与界面说明调整，无数据库 / 状态文件格式变化，向后兼容 v1.1.0 用户数据 |
| 工作区 | 已推送 `origin/fix/m6-review-defects`，已合并 `main` 并打附注标签 `v1.1.1` |

### 6.2 合并建议

**已合并 `main`。** 四项修复逐项对照本报告，无遗漏、无过度改动；观察项 4.1–4.2 与 M6.3 前置障碍按建议保留记录。已打 `v1.1.1` 标签并创建 GitHub Release（`DesktopOrganizer-Setup-1.1.1.exe`）。

---

## 7. 关键文件索引

> 索引中的「问题 N」指向第 3 节的评审时状态；对应修复位置见第 6 节「修复状态」列。

| 路径 | 内容 |
| --- | --- |
| `src/DesktopOrganizer.Wallpapers/WallpaperManager.cs` | 壁纸管理器：聚合两个 Provider、状态持久化、DDW 定时切换（**问题 3，已修复**） |
| `src/DesktopOrganizer.Wallpapers/DDW/DdwThemeParser.cs` | DDW 解析：`.ddw` 压缩包与解压文件夹（**观察项 4.1**） |
| `src/DesktopOrganizer.Wallpapers/DDW/DdwTimeSelector.cs` | DDW 时段选择纯函数（**问题 4**） |
| `src/DesktopOrganizer.Wallpapers/DDW/DdwWallpaperProvider.cs` | DDW 主题库管理：导入 / 扫描 / 应用 / 删除（**观察项 4.2**） |
| `src/DesktopOrganizer.Wallpapers/WallpaperEngine/WallpaperEngineScanner.cs` | Steam 库定位与创意工坊扫描（**问题 1，已修复**） |
| `src/DesktopOrganizer.Wallpapers/WallpaperEngine/WallpaperEngineProvider.cs` | Wallpaper Engine 资源提供者，调用官方命令行 |
| `src/DesktopOrganizer.Wallpapers/Windows/WindowsDesktopWallpaperService.cs` | `IDesktopWallpaper` COM + `SystemParametersInfo` 回退 |
| `src/DesktopOrganizer.Wallpapers/Abstractions/IWallpaperProvider.cs` | 壁纸提供者接口（**问题 2，已修复**） |
| `src/DesktopOrganizer.Wallpapers/Abstractions/NullWallpaperProvider.cs` | 空实现（**已移除**，问题 2） |
| `src/DesktopOrganizer.App/ViewModels/WallpapersViewModel.cs` | 壁纸管理页 ViewModel（**已实现 `IDisposable`**） |
| `src/DesktopOrganizer.App/Views/WallpapersView.xaml` | 壁纸管理页视图（**问题 4，已补充固定时段说明**） |
| `src/DesktopOrganizer.Widgets/WidgetHost/WidgetWindow.cs` | 小组件宿主窗口（**M6.3 前置障碍**） |
| `tests/Wallpapers.Tests/` | 5 个测试文件共 27 项 |

---

## 8. 常用命令

```powershell
# 构建（必须 0 错误 0 新增警告）
dotnet build DesktopOrganizer.slnx

# 全部测试
dotnet test DesktopOrganizer.slnx

# 仅壁纸模块测试
dotnet test tests/Wallpapers.Tests/Wallpapers.Tests.csproj

# Release 自包含发布
powershell -File installer\publish.ps1

# 编译安装包（需 Inno Setup 6+）
ISCC.exe installer\DesktopOrganizer.iss
```

分支约定见 [README.md](../README.md#开发与-git-协作规范)：本次修复在 `fix/m6-review-defects` 分支完成，已合并 `main` 并打 `v1.1.1` 标签。
