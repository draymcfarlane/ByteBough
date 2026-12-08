using ByteBough.Core.Formatting;
using ByteBough.Core.Labels;

namespace ByteBough.Core.Tests.Labels;

public class LabelPaletteTests
{
    public static TheoryData<LabelKind, bool> EveryKindInBothThemes()
    {
        var data = new TheoryData<LabelKind, bool>();
        foreach (var kind in Enum.GetValues<LabelKind>())
        {
            data.Add(kind, true);
            data.Add(kind, false);
        }

        return data;
    }

    [Fact]
    public void Every_label_kind_has_colours_in_both_themes()
    {
        foreach (var kind in Enum.GetValues<LabelKind>())
        {
            var dark = LabelPalette.For(kind, dark: true);
            var light = LabelPalette.For(kind, dark: false);

            Assert.NotEqual(dark, light);
            Assert.NotEqual(dark.Back, dark.Fore);
            Assert.NotEqual(light.Back, light.Fore);
            // A dark chip sits on a dark page, a light one on a light page.
            Assert.True(ColorContrast.Ratio(dark.Back, 0x000000) < ColorContrast.Ratio(light.Back, 0x000000), kind.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(EveryKindInBothThemes))]
    public void Every_label_chip_is_readable_in_both_themes(LabelKind kind, bool dark)
    {
        var colors = LabelPalette.For(kind, dark);

        Assert.True(ColorContrast.Ratio(colors.Back, colors.Fore) >= 4.5,
            $"{kind} ({(dark ? "dark" : "light")}): {ColorContrast.Ratio(colors.Back, colors.Fore):0.00}");
    }

    [Theory]
    // The dark chips are the designs' (3-explorer.html, 4-suggestions.html).
    [InlineData(LabelKind.System, 0x3A2224u, 0xF4A3A6u)]
    [InlineData(LabelKind.NotScanned, 0x3A2224u, 0xF4A3A6u)]
    [InlineData(LabelKind.Cache, 0x1D3533u, 0x6EE0D3u)]
    [InlineData(LabelKind.Temp, 0x1D3533u, 0x6EE0D3u)]
    [InlineData(LabelKind.InstalledApps, 0x1F2A40u, 0x9CBBFFu)]
    [InlineData(LabelKind.AppOwned, 0x1F2A40u, 0x9CBBFFu)]
    [InlineData(LabelKind.Duplicate, 0x1F2A40u, 0x9CBBFFu)]
    [InlineData(LabelKind.LikelyVersion, 0x2E2540u, 0xCDB0FFu)]
    [InlineData(LabelKind.OldDownload, 0x3A3020u, 0xF5C77Au)]
    [InlineData(LabelKind.YourFiles, 0x262A30u, 0xC9CDD3u)]
    [InlineData(LabelKind.Unknown, 0x262A30u, 0xC9CDD3u)]
    public void Dark_chips_are_the_designs(LabelKind kind, uint back, uint fore)
    {
        Assert.Equal(new ChipColors(back, fore), LabelPalette.For(kind, dark: true));
    }
}
