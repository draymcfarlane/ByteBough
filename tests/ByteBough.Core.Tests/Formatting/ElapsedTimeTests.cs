using ByteBough.Core.Formatting;

namespace ByteBough.Core.Tests.Formatting;

public class ElapsedTimeTests
{
    [Theory]
    [InlineData(7, "0:07")]
    [InlineData(65, "1:05")]
    [InlineData(720, "12:00")]
    [InlineData(3723, "1:02:03")]
    [InlineData(7.9, "0:07")]
    public void Formats_like_a_clock(double seconds, string expected) =>
        Assert.Equal(expected, ElapsedTime.Format(TimeSpan.FromSeconds(seconds)));
}
