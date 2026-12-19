using DesktopOrganizer.Core.Models;

namespace DesktopOrganizer.Core.Services;

/// <summary>分组归属判定：图标中心点是否落在展开分组的内容区矩形内（调用方按面板 Z 序从上到下传入分组）。</summary>
public static class GroupHitTester
{
    public static PixelRect GetContentRect(DesktopGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var contentHeight = Math.Max(0, group.Height - GroupGridMetrics.TitleBarHeight);
        return new PixelRect(
            group.X,
            group.Y + GroupGridMetrics.TitleBarHeight,
            group.Width,
            contentHeight);
    }

    /// <summary>按 Z 序从上到下查找命中的第一个展开分组；未命中返回 null。</summary>
    public static DesktopGroup? FindTargetGroup(
        IReadOnlyList<DesktopGroup> groupsTopToBottom,
        PixelPoint iconCenter)
    {
        ArgumentNullException.ThrowIfNull(groupsTopToBottom);

        foreach (var group in groupsTopToBottom)
        {
            if (group.IsCollapsed)
            {
                continue;
            }

            if (Contains(GetContentRect(group), iconCenter))
            {
                return group;
            }
        }

        return null;
    }

    public static bool Contains(PixelRect rect, PixelPoint point) =>
        point.X >= rect.X &&
        point.X < rect.X + rect.Width &&
        point.Y >= rect.Y &&
        point.Y < rect.Y + rect.Height;
}
