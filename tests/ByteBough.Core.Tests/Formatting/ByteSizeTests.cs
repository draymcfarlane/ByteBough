using ByteBough.Core.Formatting;

namespace ByteBough.Core.Tests.Formatting;

public class ByteSizeTests
{
    // Values from the designs. Binary units, like File Explorer: 1 KB = 1024 bytes.
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(1_536L, "1.5 KB")]
    [InlineData(39_845_888L, "38 MB")]
    [InlineData(6_549_825_126L, "6.1 GB")]
    [InlineData(9_663_676_416L, "9.0 GB")]
    [InlineData(11_489_037_517L, "10.7 GB")]
    [InlineData(76_235_669_504L, "71 GB")]
    [InlineData(442_381_631_488L, "412 GB")]
    [InlineData(1_484_340_697_498L, "1.35 TB")]
    public void Formats_sizes_like_the_designs(long bytes, string expected)
    {
        Assert.Equal(expected, ByteSize.Format(bytes));
    }

    [Fact]
    public void Value_that_rounds_to_1024_GB_is_shown_as_TB()
    {
        // 1 byte short of 1 TB would round to "1024 GB".
        Assert.Equal("1.00 TB", ByteSize.Format(1_099_511_627_775L));
    }

    [Fact]
    public void Value_that_rounds_to_1024_MB_is_shown_as_GB()
    {
        Assert.Equal("1.0 GB", ByteSize.Format(1_073_741_823L));
    }

    [Fact]
    public void Under_one_KB_is_shown_in_bytes()
    {
        Assert.Equal("1023 B", ByteSize.Format(1_023L));
    }
}
