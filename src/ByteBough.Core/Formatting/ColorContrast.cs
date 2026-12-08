namespace ByteBough.Core.Formatting;

/// <summary>
/// How readable one colour is on another, as the WCAG 2 contrast ratio: 1 (no contrast) to 21 (black on white).
/// Normal-size text needs at least 4.5.
/// </summary>
public static class ColorContrast
{
    /// <summary>The contrast ratio of two 0xRRGGBB colours. The order doesn't matter.</summary>
    public static double Ratio(uint rgbA, uint rgbB)
    {
        double a = Luminance(rgbA);
        double b = Luminance(rgbB);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    // WCAG's relative luminance: undo the sRGB curve on each channel, then weight them as the eye does.
    private static double Luminance(uint rgb) =>
        0.2126 * Linear(rgb >> 16) + 0.7152 * Linear(rgb >> 8) + 0.0722 * Linear(rgb);

    private static double Linear(uint channel)
    {
        double c = (channel & 0xFF) / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
