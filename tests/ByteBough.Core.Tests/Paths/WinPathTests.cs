using ByteBough.Core.Paths;

namespace ByteBough.Core.Tests.Paths;

public class WinPathTests
{
    [Theory]
    [InlineData(@"c:\windows\system32", @"C:\Windows", true)]   // case doesn't matter, on any OS
    [InlineData(@"C:\WindowsApps", @"C:\Windows", false)]        // a longer name is not "under"
    [InlineData(@"C:\Windows", @"C:\Windows\", true)]            // trailing backslash doesn't matter
    [InlineData(@"C:\Windows", @"C:\Windows", true)]
    [InlineData(@"C:\Users", @"C:\", true)]                      // under a drive root
    [InlineData(@"C:\", @"C:\Users", false)]
    [InlineData(@"D:\Windows", @"C:\Windows", false)]
    public void IsSameOrUnder(string path, string root, bool expected)
    {
        Assert.Equal(expected, WinPath.IsSameOrUnder(path, root));
    }

    [Theory]
    [InlineData(@"C:\", "Users", @"C:\Users")]
    [InlineData(@"C:\Users", "you", @"C:\Users\you")]
    [InlineData(@"C:\Users\", "you", @"C:\Users\you")]
    public void Combine(string folder, string name, string expected)
    {
        Assert.Equal(expected, WinPath.Combine(folder, name));
    }

    [Theory]
    [InlineData(@"C:\Users\you", "you")]
    [InlineData(@"C:\Users\you\", "you")]
    [InlineData(@"C:\", @"C:\")]
    public void GetName(string path, string expected)
    {
        Assert.Equal(expected, WinPath.GetName(path));
    }

    [Theory]
    [InlineData(@"C:\Users\you", @"C:\Users")]
    [InlineData(@"C:\Users\you\", @"C:\Users")]
    [InlineData(@"C:\Users", @"C:\")]
    [InlineData(@"C:\", null)]
    public void GetParent(string path, string? expected)
    {
        Assert.Equal(expected, WinPath.GetParent(path));
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData(@"e:\", true)]
    [InlineData(@"C:", true)]
    [InlineData(@"C:\Users", false)]
    [InlineData(@"\\server\share", false)]
    public void IsDriveRoot(string path, bool expected)
    {
        Assert.Equal(expected, WinPath.IsDriveRoot(path));
    }
}
