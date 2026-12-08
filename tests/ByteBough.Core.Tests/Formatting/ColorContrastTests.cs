using ByteBough.Core.Formatting;

namespace ByteBough.Core.Tests.Formatting;

public class ColorContrastTests
{
    [Fact]
    public void Contrast_ratio_matches_known_values()
    {
        // WCAG 2: black on white is the most contrast there is, 21:1. A colour on itself is 1:1.
        Assert.Equal(21.0, ColorContrast.Ratio(0x000000, 0xFFFFFF), 3);
        Assert.Equal(21.0, ColorContrast.Ratio(0xFFFFFF, 0x000000), 3);
        Assert.Equal(1.0, ColorContrast.Ratio(0x5BD68A, 0x5BD68A), 3);

        // #767676 is the lightest grey that passes 4.5:1 on white; #777777 just misses it.
        Assert.True(ColorContrast.Ratio(0x767676, 0xFFFFFF) >= 4.5);
        Assert.True(ColorContrast.Ratio(0x777777, 0xFFFFFF) < 4.5);
    }
}
