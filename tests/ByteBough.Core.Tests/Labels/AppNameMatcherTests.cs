using ByteBough.Core.Labels;

namespace ByteBough.Core.Tests.Labels;

public class AppNameMatcherTests
{
    private static readonly InstalledApp XyzEditor = new("Xyz Editor 2.3 (64-bit)", "Xyz Corp", @"C:\Program Files\Xyz Editor");
    private static readonly InstalledApp Chrome = new("Google Chrome", "Google LLC", null);
    private static readonly InstalledApp Python = new("Python 3.12.1 (64-bit)", "Python Software Foundation", null);

    [Theory]
    [InlineData("Xyz Editor 2.3 (64-bit)", "xyzeditor")]
    [InlineData("XyzEditor", "xyzeditor")]
    [InlineData("Python 3.12.1 (64-bit)", "python")]
    [InlineData("Python312", "python")]
    [InlineData("Notepad++", "notepad")]
    [InlineData("7-Zip 23.01 (x64)", "7zip")]
    [InlineData("Some App x64 v2", "someapp")]
    public void Normalize(string name, string expected)
    {
        Assert.Equal(expected, AppNameMatcher.Normalize(name));
    }

    [Fact]
    public void Match_finds_app_by_folder_name()
    {
        Assert.Same(XyzEditor, AppNameMatcher.Match("XyzEditor", [Chrome, XyzEditor, Python]));
        Assert.Same(Python, AppNameMatcher.Match("Python312", [Chrome, XyzEditor, Python]));
    }

    [Fact]
    public void Match_returns_null_when_nothing_matches()
    {
        Assert.Null(AppNameMatcher.Match("Mystery", [Chrome, XyzEditor, Python]));
        Assert.Null(AppNameMatcher.Match("Chrome", [Chrome])); // only a part of the name: too loose at this level
    }

    [Fact]
    public void Match_ignores_names_too_short_to_mean_anything()
    {
        Assert.Null(AppNameMatcher.Match("X 2", [new InstalledApp("X", null, null)]));
    }

    [Fact]
    public void MatchWithin_a_publishers_apps_accepts_part_of_the_name()
    {
        Assert.Same(Chrome, AppNameMatcher.MatchWithin("Chrome", [Chrome]));
        Assert.Null(AppNameMatcher.MatchWithin("Photos", [Chrome]));
    }

    [Theory]
    [InlineData("Xyz Editor 2.3 (64-bit)", "Xyz Editor")]
    [InlineData("Steam", "Steam")]
    [InlineData("Python 3.12.1 (64-bit)", "Python")]
    public void ShortName_drops_versions_and_bracketed_notes(string name, string expected)
    {
        Assert.Equal(expected, AppNameMatcher.ShortName(name));
    }
}
