using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace Desktop.Tests;

public sealed class GroupHitTesterTests
{
    [Fact]
    public void FindTargetGroup_HitsFirstExpandedGroupInZOrder()
    {
        var top = CreateGroup("top", x: 100, y: 100, width: 320, height: 360);
        var bottom = CreateGroup("bottom", x: 150, y: 120, width: 320, height: 360);

        var hit = GroupHitTester.FindTargetGroup(new[] { top, bottom }, new PixelPoint(200, 200));

        Assert.NotNull(hit);
        Assert.Equal("top", hit.Id);
    }

    [Fact]
    public void FindTargetGroup_SkipsCollapsedGroup()
    {
        var collapsed = CreateGroup("collapsed", x: 100, y: 100, width: 320, height: 360);
        collapsed.IsCollapsed = true;
        var expanded = CreateGroup("expanded", x: 100, y: 100, width: 320, height: 360);

        var hit = GroupHitTester.FindTargetGroup(new[] { collapsed, expanded }, new PixelPoint(150, 200));

        Assert.NotNull(hit);
        Assert.Equal("expanded", hit.Id);
    }

    [Fact]
    public void FindTargetGroup_ReturnsNull_WhenPointOutsideContent()
    {
        var group = CreateGroup("group", x: 100, y: 100, width: 320, height: 360);

        Assert.Null(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(50, 50)));
        Assert.Null(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(430, 200)));
        Assert.Null(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(100, 460)));
    }

    [Fact]
    public void ContentRect_ExcludesTitleBar_AndBoundaryIsHalfOpen()
    {
        var group = CreateGroup("group", x: 100, y: 100, width: 320, height: 360);
        var content = GroupHitTester.GetContentRect(group);

        Assert.Equal(new PixelRect(100, 136, 320, 324), content);

        // 标题栏区域不属于内容区
        Assert.Null(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(150, 120)));
        // 左上角包含、右边界不包含
        Assert.NotNull(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(100, 136)));
        Assert.Null(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(420, 200)));
        Assert.NotNull(GroupHitTester.FindTargetGroup(new[] { group }, new PixelPoint(419, 200)));
    }

    private static DesktopGroup CreateGroup(string id, int x, int y, int width, int height) =>
        new()
        {
            Id = id,
            Name = id,
            X = x,
            Y = y,
            Width = width,
            Height = height,
            MonitorId = @"\\.\DISPLAY1"
        };
}
