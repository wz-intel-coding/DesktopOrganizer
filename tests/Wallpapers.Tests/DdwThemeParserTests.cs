using DesktopOrganizer.Wallpapers.Ddw;

namespace Wallpapers.Tests;

public sealed class DdwThemeParserTests
{
    [Fact]
    public void Parse_ReadsMetadataAndResolvesPatternEntries()
    {
        using var temp = new TempDirectory();
        var path = DdwTestArchive.CreateStandardTheme(temp.Path);

        var theme = DdwThemeParser.Parse(path);

        Assert.Equal("Test Theme", theme.DisplayName);
        Assert.Equal("Unit Test", theme.ImageCredits);
        Assert.Equal("wall_*.jpeg", theme.ImageFilenamePattern);
        Assert.Equal([2], theme.SunriseImages.Select(slot => slot.Number));
        Assert.Equal(["wall_2.jpeg"], theme.SunriseImages.Select(slot => slot.EntryName));
        Assert.Equal([3, 4], theme.DayImages.Select(slot => slot.Number));
        Assert.Equal([5], theme.SunsetImages.Select(slot => slot.Number));
        Assert.Equal([1], theme.NightImages.Select(slot => slot.Number));
    }

    [Fact]
    public void Parse_SupportsThemeNamedJsonEntry()
    {
        using var temp = new TempDirectory();
        const string json = """
            {
              "imageFilename": "my_*.jpg",
              "dayImageList": [1]
            }
            """;
        var path = DdwTestArchive.Create(temp.Path, "MyTheme.ddw", "MyTheme.json", json, ("my_1.jpg", "IMG"));

        var theme = DdwThemeParser.Parse(path);

        // 未提供 displayName 时回退为文件名
        Assert.Equal("MyTheme", theme.DisplayName);
        Assert.Equal("my_1.jpg", theme.DayImages[0].EntryName);
    }

    [Fact]
    public void Parse_ReadsExtractedThemeFolder()
    {
        using var temp = new TempDirectory();
        var folder = DdwTestArchive.CreateExtractedTheme(temp.Combine("MyThemeFolder"));

        var theme = DdwThemeParser.Parse(folder);

        Assert.Equal("Extracted Theme", theme.DisplayName);
        Assert.Equal("Unit Test", theme.ImageCredits);
        Assert.Equal([3, 4], theme.DayImages.Select(slot => slot.Number));
        Assert.Equal(["wall_3.jpeg", "wall_4.jpeg"], theme.DayImages.Select(slot => slot.EntryName));
    }

    [Fact]
    public void Parse_ThrowsForInvalidArchives()
    {
        using var temp = new TempDirectory();

        var noJson = DdwTestArchive.Create(temp.Path, "nojson.ddw", "readme.txt", "hello");
        Assert.Throws<InvalidDataException>(() => DdwThemeParser.Parse(noJson));

        const string noWildcard = """
            { "imageFilename": "fixed.jpeg", "dayImageList": [1] }
            """;
        var noWildcardPath = DdwTestArchive.Create(temp.Path, "nowild.ddw", "theme.json", noWildcard, ("fixed.jpeg", "IMG"));
        Assert.Throws<InvalidDataException>(() => DdwThemeParser.Parse(noWildcardPath));

        const string missingImage = """
            { "imageFilename": "wall_*.jpeg", "dayImageList": [1, 2] }
            """;
        var missingPath = DdwTestArchive.Create(temp.Path, "missing.ddw", "theme.json", missingImage, ("wall_1.jpeg", "IMG"));
        Assert.Throws<InvalidDataException>(() => DdwThemeParser.Parse(missingPath));

        const string emptyLists = """
            { "imageFilename": "wall_*.jpeg", "dayImageList": [] }
            """;
        var emptyPath = DdwTestArchive.Create(temp.Path, "empty.ddw", "theme.json", emptyLists, ("wall_1.jpeg", "IMG"));
        Assert.Throws<InvalidDataException>(() => DdwThemeParser.Parse(emptyPath));
    }
}
