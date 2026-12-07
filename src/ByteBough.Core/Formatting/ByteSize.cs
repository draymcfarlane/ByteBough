using System.Globalization;

namespace ByteBough.Core.Formatting;

/// <summary>
/// Formats byte counts the way the designs show them, in binary units like File Explorer
/// (1 KB = 1024 bytes): "512 B", "6.1 GB", "10.7 GB", "71 GB", "412 GB", "1.35 TB".
/// </summary>
public static class ByteSize
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];
    private const int TerabyteUnit = 4;

    public static string Format(long bytes)
    {
        if (bytes < 1024)
        {
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // Rounding can push a value to 1024 (e.g. 1023.99 GB); show it in the next unit up instead.
        while (true)
        {
            string? text = TryFormat(value, unit);
            if (text is not null || unit == Units.Length - 1)
            {
                return (text ?? Math.Round(value, 2).ToString("0.00", CultureInfo.InvariantCulture)) + " " + Units[unit];
            }

            value /= 1024;
            unit++;
        }
    }

    /// <summary>Returns the number text, or null when it rounds up to 1024 and belongs in the next unit.</summary>
    private static string? TryFormat(double value, int unit)
    {
        if (unit >= TerabyteUnit)
        {
            double r2 = Math.Round(value, 2, MidpointRounding.AwayFromZero);
            return r2 >= 1024 ? null : r2.ToString("0.00", CultureInfo.InvariantCulture);
        }

        double r1 = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        if (r1 < 10)
        {
            return r1.ToString("0.0", CultureInfo.InvariantCulture);
        }

        if (r1 < 100)
        {
            return r1.ToString("0.#", CultureInfo.InvariantCulture);
        }

        double r0 = Math.Round(value, 0, MidpointRounding.AwayFromZero);
        return r0 >= 1024 ? null : r0.ToString("0", CultureInfo.InvariantCulture);
    }
}
