using DesktopOrganizer.Core.Interfaces;
using DesktopOrganizer.Core.Models;
using DesktopOrganizer.Widgets.Settings;

namespace Widgets.Tests;

public sealed class WidgetSettingsTests
{
    [Fact]
    public void Parse_EmptyOrCorruptJson_FallsBackToDefaults_AndCorruptLogsWarning()
    {
        var logger = new TestLogger();

        var corrupt = WidgetSettingsCodec.ParseDigitalClock("{ not json", logger);
        Assert.True(corrupt.Use24Hour);
        Assert.True(corrupt.ShowDate);
        Assert.True(corrupt.ShowWeekday);
        Assert.Equal(48, corrupt.FontSize);
        Assert.Equal("#FFFFFF", corrupt.FontColor);
        Assert.Equal(0.35, corrupt.BackgroundOpacity, 3);
        Assert.Single(logger.Warnings);

        var empty = WidgetSettingsCodec.ParseDigitalClock(null, logger);
        Assert.Equal(48, empty.FontSize);
        Assert.Equal(0.35, empty.BackgroundOpacity, 3);
        var analog = WidgetSettingsCodec.ParseAnalogClock(string.Empty);
        Assert.Equal(0.25, analog.BackgroundOpacity, 3);
        Assert.False(analog.ShowDate);
    }

    [Fact]
    public void Parse_MissingFields_UsesDefaults_AndIgnoresUnknownProperties()
    {
        var settings = WidgetSettingsCodec.ParseCalendar("{\"weekStartDay\":\"Sunday\",\"unknownField\":123}");

        Assert.Equal(WeekStartDay.Sunday, settings.WeekStartDay);
        Assert.Equal(14, settings.FontSize);
        Assert.Equal("#FFFFFF", settings.FontColor);
        Assert.Equal(0.45, settings.BackgroundOpacity, 3);
    }

    [Fact]
    public void Parse_InvalidValues_FallBackToDefaultsAndLogWarnings()
    {
        var logger = new TestLogger();
        var settings = WidgetSettingsCodec.ParseAnalogClock(
            "{\"fontSize\":9999,\"fontColor\":\"red\",\"backgroundOpacity\":2.0,\"showDate\":\"yes\"}",
            logger);

        Assert.Equal(14, settings.FontSize);
        Assert.Equal("#FFFFFF", settings.FontColor);
        Assert.Equal(0.25, settings.BackgroundOpacity, 3);
        Assert.False(settings.ShowDate);
        Assert.Equal(4, logger.Warnings.Count);

        var calendar = WidgetSettingsCodec.ParseCalendar("{\"weekStartDay\":\"Friday\"}", logger);
        Assert.Equal(WeekStartDay.Monday, calendar.WeekStartDay);
        Assert.Equal(5, logger.Warnings.Count);
    }

    [Fact]
    public void SerializeThenParse_RoundTrips()
    {
        var digital = new DigitalClockSettings
        {
            Use24Hour = false,
            ShowDate = false,
            ShowWeekday = true,
            FontSize = 36,
            FontColor = "#12AB34",
            BackgroundOpacity = 0.6
        };
        var json = WidgetSettingsCodec.Serialize(digital);
        Assert.Contains("\"use24Hour\":false", json);
        Assert.Contains("\"fontColor\":\"#12AB34\"", json);
        var parsed = WidgetSettingsCodec.ParseDigitalClock(json);
        Assert.False(parsed.Use24Hour);
        Assert.False(parsed.ShowDate);
        Assert.True(parsed.ShowWeekday);
        Assert.Equal(36, parsed.FontSize);
        Assert.Equal("#12AB34", parsed.FontColor);
        Assert.Equal(0.6, parsed.BackgroundOpacity, 3);

        var calendar = new CalendarSettings
        {
            WeekStartDay = WeekStartDay.Sunday,
            FontSize = 18,
            FontColor = "#AABBCC",
            BackgroundOpacity = 0.7
        };
        var calendarJson = WidgetSettingsCodec.Serialize(calendar);
        Assert.Contains("\"weekStartDay\":\"Sunday\"", calendarJson);
        var parsedCalendar = WidgetSettingsCodec.ParseCalendar(calendarJson);
        Assert.Equal(WeekStartDay.Sunday, parsedCalendar.WeekStartDay);
        Assert.Equal(18, parsedCalendar.FontSize);
    }

    private sealed class TestLogger : IAppLogger
    {
        public List<string> Warnings { get; } = [];

        public List<string> Messages { get; } = [];

        public void Trace(string message) => Messages.Add(message);

        public void Debug(string message) => Messages.Add(message);

        public void Info(string message) => Messages.Add(message);

        public void Warn(string message) => Warnings.Add(message);

        public void Error(string message, Exception? exception = null) => Messages.Add(message);
    }
}
