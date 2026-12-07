using ByteBough.Core.Updates;
using static ByteBough.Core.Tests.Updates.AppVersionTests;

namespace ByteBough.Core.Tests.Updates;

public class UpdatePromptTests
{
    [Fact]
    public void Automatic_check_opens_the_dialog_once_per_version()
    {
        Assert.True(UpdatePrompt.ShouldOpenDialog(V("0.2.0"), putOff: null, manual: false));
        Assert.False(UpdatePrompt.ShouldOpenDialog(V("0.2.0"), putOff: V("0.2.0"), manual: false));
    }

    [Fact]
    public void Manual_check_always_opens_it()
    {
        Assert.True(UpdatePrompt.ShouldOpenDialog(V("0.2.0"), putOff: V("0.2.0"), manual: true));
    }

    [Fact]
    public void A_version_newer_than_the_one_put_off_opens_it_again()
    {
        Assert.True(UpdatePrompt.ShouldOpenDialog(V("0.3.0"), putOff: V("0.2.0"), manual: false));
    }
}
