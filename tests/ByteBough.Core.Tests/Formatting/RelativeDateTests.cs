using ByteBough.Core.Formatting;

namespace ByteBough.Core.Tests.Formatting;

public class RelativeDateTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 15, 30, 0);

    [Theory]
    [InlineData("2026-12-07 08:00", "Today")]
    [InlineData("2026-12-06 23:59", "Yesterday")]
    [InlineData("2026-12-05 12:00", "2 days ago")]
    [InlineData("2026-12-01 12:00", "6 days ago")]
    [InlineData("2026-11-30 12:00", "Last week")]   // 7 days
    [InlineData("2026-11-24 12:00", "Last week")]   // 13 days
    [InlineData("2026-11-08 12:00", "Nov 8")]
    [InlineData("2025-11-08 12:00", "Nov 8, 2025")]
    [InlineData("2026-12-08 09:00", "Today")]       // a clock that ran ahead
    public void Describes_how_long_ago(string when, string expected)
    {
        var whenLocal = DateTime.ParseExact(when, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, RelativeDate.Describe(whenLocal, Now));
    }
}
