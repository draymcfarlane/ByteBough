using System.Globalization;

namespace ByteBough.Core.Scanning;

/// <summary>The progress line on the Scanning screen for whole-drive scans: "64% · about 4 seconds left".</summary>
public static class ScanEta
{
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Time left at the rate so far, or null when there's nothing sensible to say: in the first 3 seconds
    /// (the rate jumps around), before anything is found, or once found reaches expected.
    /// </summary>
    public static TimeSpan? Estimate(long bytesFound, long bytesExpected, TimeSpan elapsed)
    {
        if (elapsed < WarmUp || bytesFound <= 0 || bytesFound >= bytesExpected)
        {
            return null;
        }

        double secondsLeft = elapsed.TotalSeconds * (bytesExpected - bytesFound) / bytesFound;
        return TimeSpan.FromSeconds(secondsLeft);
    }

    /// <summary>"about 4 seconds left", "about 2 minutes left", "about 1 hour left".</summary>
    public static string Describe(TimeSpan remaining)
    {
        double seconds = Math.Round(remaining.TotalSeconds, MidpointRounding.AwayFromZero);
        if (seconds < 60)
        {
            return About(Math.Max(1, seconds), "second");
        }

        double minutes = Math.Round(remaining.TotalMinutes, MidpointRounding.AwayFromZero);
        if (minutes < 60)
        {
            return About(minutes, "minute");
        }

        return About(Math.Round(remaining.TotalHours, MidpointRounding.AwayFromZero), "hour");
    }

    /// <summary>Share of the expected bytes found, 0–99. It shows 99 until the scan is actually done.</summary>
    public static int Percent(long bytesFound, long bytesExpected)
    {
        if (bytesExpected <= 0 || bytesFound <= 0)
        {
            return 0;
        }

        return (int)Math.Min(99, bytesFound * 100.0 / bytesExpected);
    }

    private static string About(double value, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"about {value:0} {unit}{(value == 1 ? "" : "s")} left");
}
