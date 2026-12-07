using ByteBough.Windows.Folders;

namespace ByteBough.Windows.Tests.Folders;

// Read-only: reads one registry value.
public class LastAccessTrackingTests
{
    [Theory]
    [InlineData(0x0, true)]                 // the old "enabled"
    [InlineData(0x1, false)]                // the old "disabled"
    [InlineData(unchecked((int)0x80000000), true)]  // user managed, enabled
    [InlineData(unchecked((int)0x80000001), false)] // user managed, disabled
    [InlineData(unchecked((int)0x80000002), true)]  // system managed, enabled
    [InlineData(unchecked((int)0x80000003), false)] // system managed, disabled
    public void Lowest_bit_set_means_not_tracked(int value, bool tracked)
    {
        Assert.Equal(tracked, LastAccessTracking.IsTrackedFrom(value));
    }

    [Fact]
    public void Missing_setting_counts_as_not_tracked()
    {
        Assert.False(LastAccessTracking.IsTrackedFrom(null));
    }

    [Fact]
    public void Reading_this_PCs_setting_does_not_throw()
    {
        _ = LastAccessTracking.IsTracked();
    }
}
