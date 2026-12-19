using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>
/// M3.1 首次启动默认分组初始化：内置「常用软件 / 工作文件 / 文件夹 / 临时文件」4 个分组，
/// 在主显示器工作区右侧自上而下排布（默认尺寸 320×360 DIP、距右 / 上边缘 24 DIP、分组间距 16 DIP，底部超出时向左换列）。
/// 通过 AppSettings 的 defaultGroupsInitialized 标记保证只初始化一次（用户删除全部默认分组后不会再次自动创建）。
/// </summary>
public sealed class DefaultGroupInitializer
{
    public const int DefaultWidthDip = 320;
    public const int DefaultHeightDip = 360;
    public const int EdgeMarginDip = 24;
    public const int GroupGapDip = 16;

    public static readonly IReadOnlyList<string> DefaultGroupNames =
    [
        "常用软件",
        "工作文件",
        "文件夹",
        "临时文件"
    ];

    private readonly IDesktopGroupService _groupService;
    private readonly IMonitorService _monitorService;
    private readonly IAppSettingsService _settingsService;
    private readonly IAppLogger? _logger;

    public DefaultGroupInitializer(
        IDesktopGroupService groupService,
        IMonitorService monitorService,
        IAppSettingsService settingsService,
        IAppLogger? logger = null)
    {
        _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _logger = logger;
    }

    /// <summary>
    /// 首次启动时创建 4 个默认分组并写入初始化标记。
    /// 已初始化过（标记为 true）或数据库中已存在任意分组时不再创建，仅确保标记被写入。
    /// </summary>
    /// <returns>本次调用是否创建了默认分组。</returns>
    public async Task<bool> EnsureInitializedAsync(CancellationToken cancellationToken = default)
    {
        var preferences = await _settingsService.LoadAsync(cancellationToken);
        if (preferences.DefaultGroupsInitialized)
        {
            return false;
        }

        var existing = await _groupService.GetGroupsAsync(cancellationToken);
        var created = false;
        if (existing.Count == 0)
        {
            var monitor = _monitorService.GetPrimaryMonitor();
            var bounds = ComputeDefaultBounds(monitor, DefaultGroupNames.Count);
            for (int i = 0; i < DefaultGroupNames.Count; i++)
            {
                await _groupService.CreateGroupAsync(DefaultGroupNames[i], monitor.MonitorId, bounds[i], cancellationToken);
            }

            created = true;
            _logger?.Info($"首次启动：已创建 {DefaultGroupNames.Count} 个默认桌面分组（{string.Join(" / ", DefaultGroupNames)}）");
        }
        else
        {
            _logger?.Info($"已存在 {existing.Count} 个分组，跳过默认分组创建并写入初始化标记");
        }

        preferences.DefaultGroupsInitialized = true;
        await _settingsService.SaveAsync(preferences, cancellationToken);
        return created;
    }

    /// <summary>
    /// 计算默认分组在主显示器工作区右侧的排布位置（返回坐标相对所属显示器左上角的物理像素）。
    /// 自上而下排列；若下一个分组底部超出工作区则换到左侧一列重新自上而下排列。
    /// </summary>
    public static IReadOnlyList<PixelRect> ComputeDefaultBounds(MonitorDescriptor monitor, int count)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        if (count <= 0)
        {
            return Array.Empty<PixelRect>();
        }

        var scale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
        var width = Math.Max(1, (int)Math.Round(DefaultWidthDip * scale));
        var height = Math.Max(1, (int)Math.Round(DefaultHeightDip * scale));
        var margin = (int)Math.Round(EdgeMarginDip * scale);
        var gap = (int)Math.Round(GroupGapDip * scale);

        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workRight = workLeft + monitor.WorkArea.Width;
        var workBottom = workTop + monitor.WorkArea.Height;

        var result = new List<PixelRect>(count);
        var column = 0;
        var row = 0;
        var x = workRight - margin - width;
        var y = workTop + margin;
        for (int i = 0; i < count; i++)
        {
            if (row > 0 && y + height > workBottom)
            {
                column++;
                row = 0;
                x = workRight - margin - width - column * (width + gap);
                y = workTop + margin;
            }

            var clampedX = Math.Max(workLeft, x);
            result.Add(new PixelRect(clampedX, y, width, height));
            row++;
            y += height + gap;
        }

        return result;
    }

    /// <summary>
    /// M3-3：为新分组寻找不与已有分组重叠的落点（相对所属显示器左上角的物理像素）。
    /// 优先尝试默认布局序列的第 candidateIndex 个位置；若与已有分组相交，则按默认布局顺序向后并回绕寻找第一个不重叠位置；
    /// 若工作区已排满无法避免重叠，则回退到默认候选位置（调用方可记录告警）。
    /// </summary>
    public static PixelRect FindNonOverlappingBounds(
        MonitorDescriptor monitor,
        int candidateIndex,
        IReadOnlyList<PixelRect> existingRects)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(existingRects);
        if (candidateIndex < 0)
        {
            candidateIndex = 0;
        }

        var scale = monitor.DpiScale > 0 ? monitor.DpiScale : 1.0;
        var width = Math.Max(1, (int)Math.Round(DefaultWidthDip * scale));
        var height = Math.Max(1, (int)Math.Round(DefaultHeightDip * scale));
        var margin = (int)Math.Round(EdgeMarginDip * scale);
        var gap = (int)Math.Round(GroupGapDip * scale);

        var workLeft = monitor.WorkArea.X - monitor.Bounds.X;
        var workTop = monitor.WorkArea.Y - monitor.Bounds.Y;
        var workRight = workLeft + monitor.WorkArea.Width;
        var workBottom = workTop + monitor.WorkArea.Height;

        var candidates = new List<PixelRect>();
        var maxColumns = Math.Max(1, (workRight - workLeft + gap) / (width + gap));
        for (int column = 0; column < maxColumns; column++)
        {
            var x = workRight - margin - width - column * (width + gap);
            if (x < workLeft)
            {
                break;
            }

            for (int row = 0; ; row++)
            {
                var y = workTop + margin + row * (height + gap);
                if (y + height > workBottom)
                {
                    break;
                }

                candidates.Add(new PixelRect(x, y, width, height));
            }
        }

        if (candidates.Count == 0)
        {
            return ComputeDefaultBounds(monitor, candidateIndex + 1)[^1];
        }

        var start = Math.Min(candidateIndex, candidates.Count - 1);
        for (int offset = 0; offset < candidates.Count; offset++)
        {
            var candidate = candidates[(start + offset) % candidates.Count];
            if (!existingRects.Any(existing => Intersects(candidate, existing)))
            {
                return candidate;
            }
        }

        return candidates[start];
    }

    private static bool Intersects(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width &&
        a.X + a.Width > b.X &&
        a.Y < b.Y + b.Height &&
        a.Y + a.Height > b.Y;
}
