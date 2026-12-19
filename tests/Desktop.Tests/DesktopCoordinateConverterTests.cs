using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Core.Services;

namespace Desktop.Tests;

public sealed class DesktopCoordinateConverterTests
{
    [Fact]
    public void ToMonitorRelative_AndBack_Roundtrips()
    {
        var monitor = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 2560, 1600),
            new PixelRect(0, 0, 2560, 1545),
            DpiScale: 1.5,
            IsPrimary: true);

        var relative = DesktopCoordinateConverter.ToMonitorRelative(monitor, new PixelPoint(955, 353));
        Assert.Equal(new PixelPoint(955, 353), relative);

        var global = DesktopCoordinateConverter.ToVirtualDesktop(monitor, relative);
        Assert.Equal(new PixelPoint(955, 353), global);
    }

    [Fact]
    public void ToMonitorRelative_WorksForSecondaryMonitorWithNegativeOrigin()
    {
        var secondary = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(-1920, 0, 1920, 1080),
            new PixelRect(-1920, 0, 1920, 1040),
            DpiScale: 1.0,
            IsPrimary: false);

        var relative = DesktopCoordinateConverter.ToMonitorRelative(secondary, new PixelPoint(-1800, 40));
        Assert.Equal(new PixelPoint(120, 40), relative);

        var global = DesktopCoordinateConverter.ToVirtualDesktop(secondary, relative);
        Assert.Equal(new PixelPoint(-1800, 40), global);
    }

    [Fact]
    public void FindMonitorForVirtualPoint_ReturnsContainingMonitor()
    {
        var primary = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            1.0,
            IsPrimary: true);
        var secondary = new MonitorDescriptor(
            @"\\.\DISPLAY2",
            new PixelRect(1920, 0, 2560, 1440),
            new PixelRect(1920, 0, 2560, 1400),
            1.5,
            IsPrimary: false);
        var monitors = new[] { primary, secondary };

        Assert.Same(secondary, DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, new PixelPoint(2000, 100)));
        Assert.Same(primary, DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, new PixelPoint(100, 100)));
    }

    [Fact]
    public void FindMonitorForVirtualPoint_FallsBackToPrimary_WhenOutsideAllMonitors()
    {
        var primary = new MonitorDescriptor(
            @"\\.\DISPLAY1",
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            1.0,
            IsPrimary: true);
        var monitors = new[] { primary };

        Assert.Same(primary, DesktopCoordinateConverter.FindMonitorForVirtualPoint(monitors, new PixelPoint(5000, 5000)));
        Assert.Null(DesktopCoordinateConverter.FindMonitorForVirtualPoint(Array.Empty<MonitorDescriptor>(), new PixelPoint(0, 0)));
    }
}
