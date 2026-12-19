using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace Desktop.Tests;

public sealed class GroupIconGridLayoutTests
{
    [Fact]
    public void CalculateColumns_ReturnsAtLeastOneColumn()
    {
        Assert.Equal(1, GroupIconGridLayout.CalculateColumns(GroupGridMetrics.MinGroupWidth));
        Assert.Equal(1, GroupIconGridLayout.CalculateColumns(100));
        Assert.Equal(3, GroupIconGridLayout.CalculateColumns(320));
        Assert.Equal(6, GroupIconGridLayout.CalculateColumns(600));
    }

    [Fact]
    public void GetCellPosition_FillsRowMajorGrid()
    {
        // 宽度 320：usable = 296，columns = 296 / 88 = 3
        var group = new DesktopGroup { X = 100, Y = 200, Width = 320, Height = 360 };

        Assert.Equal(new PixelPoint(112, 248), GroupIconGridLayout.GetCellPosition(group, 0));
        Assert.Equal(new PixelPoint(200, 248), GroupIconGridLayout.GetCellPosition(group, 1));
        Assert.Equal(new PixelPoint(288, 248), GroupIconGridLayout.GetCellPosition(group, 2));
        Assert.Equal(new PixelPoint(112, 344), GroupIconGridLayout.GetCellPosition(group, 3));
        Assert.Equal(new PixelPoint(200, 344), GroupIconGridLayout.GetCellPosition(group, 4));
    }

    [Fact]
    public void GetCellPosition_RejectsNegativeIndex()
    {
        var group = new DesktopGroup { X = 0, Y = 0, Width = 320, Height = 360 };
        Assert.Throws<ArgumentOutOfRangeException>(() => GroupIconGridLayout.GetCellPosition(group, -1));
    }

    [Fact]
    public void SortPathsByPosition_OrdersByRowThenColumn()
    {
        var items = new (string FilePath, int X, int Y)[]
        {
            ("c", 200, 248),
            ("a", 112, 248),
            ("d", 112, 344),
            ("b", 288, 248)
        };

        var sorted = GroupIconGridLayout.SortPathsByPosition(items);

        Assert.Equal(new[] { "a", "c", "b", "d" }, sorted);
    }

    [Fact]
    public void SortPathsByPosition_UsesPathAsTieBreaker()
    {
        var items = new (string FilePath, int X, int Y)[]
        {
            ("B", 112, 248),
            ("a", 112, 248)
        };

        var sorted = GroupIconGridLayout.SortPathsByPosition(items);

        Assert.Equal(new[] { "a", "B" }, sorted);
    }
}
