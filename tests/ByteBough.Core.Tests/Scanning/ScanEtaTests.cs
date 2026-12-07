using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Scanning;

public class ScanEtaTests
{
    [Fact]
    public void Estimates_from_the_rate_so_far()
    {
        var remaining = ScanEta.Estimate(64, 100, TimeSpan.FromSeconds(7));

        Assert.NotNull(remaining);
        Assert.Equal(3.94, remaining.Value.TotalSeconds, precision: 2);
        Assert.Equal("about 4 seconds left", ScanEta.Describe(remaining.Value));
    }

    [Fact]
    public void No_estimate_in_the_first_3_seconds() =>
        Assert.Null(ScanEta.Estimate(64, 100, TimeSpan.FromSeconds(2.9)));

    [Theory]
    [InlineData(100, 100)]
    [InlineData(120, 100)]
    public void No_estimate_once_found_reaches_expected(long found, long expected) =>
        Assert.Null(ScanEta.Estimate(found, expected, TimeSpan.FromSeconds(7)));

    [Fact]
    public void No_estimate_before_anything_is_found() =>
        Assert.Null(ScanEta.Estimate(0, 100, TimeSpan.FromSeconds(7)));

    [Theory]
    [InlineData(90, "about 2 minutes left")]
    [InlineData(1, "about 1 second left")]
    [InlineData(59.7, "about 1 minute left")]
    [InlineData(7200, "about 2 hours left")]
    public void Describes_in_words(double seconds, string expected) =>
        Assert.Equal(expected, ScanEta.Describe(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(64, 100, 64)]
    [InlineData(100, 100, 99)]
    [InlineData(150, 100, 99)]
    [InlineData(5, 0, 0)]
    public void Percent_is_capped_at_99_until_the_scan_is_done(long found, long expected, int percent) =>
        Assert.Equal(percent, ScanEta.Percent(found, expected));
}
