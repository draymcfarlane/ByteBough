using ByteBough.Core.Formatting;

namespace ByteBough.Core.Tests.Formatting;

public class CountFormatTests
{
    [Theory]
    [InlineData(0L, "0")]
    [InlineData(4_120L, "4,120")]
    [InlineData(9_999L, "9,999")]
    [InlineData(10_000L, "10K")]
    [InlineData(38_000L, "38K")]
    [InlineData(1_200_000L, "1.2M")]
    public void Compact_shortens_large_counts(long count, string expected)
    {
        Assert.Equal(expected, CountFormat.Compact(count));
    }

    [Fact]
    public void Compact_moves_to_millions_when_thousands_round_to_1000()
    {
        Assert.Equal("1.0M", CountFormat.Compact(999_600L));
    }

    [Theory]
    [InlineData(0L, "0")]
    [InlineData(812_440L, "812,440")]
    public void Full_uses_thousands_separators(long count, string expected)
    {
        Assert.Equal(expected, CountFormat.Full(count));
    }
}
