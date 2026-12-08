using ByteBough.Core.Cleanup;

namespace ByteBough.Core.Tests.Cleanup;

public class CleanupLockTests
{
    private static readonly CleanupLock Development =
        CleanupLock.Development(@"C:\Users\you", @"C:\Users\you\AppData\Local\Temp\");

    [Theory]
    [InlineData(@"C:\Users\you\ByteBough-Playground", true)]
    [InlineData(@"C:\Users\you\ByteBough-Playground\Documents\report_v1.docx", true)]
    [InlineData(@"c:\users\YOU\bytebough-playground\Pictures\photo.jpg", true)]
    [InlineData(@"C:\Users\you\AppData\Local\Temp\ByteBough.Tests\0f3a\file.txt", true)]
    [InlineData(@"C:\Users\you\Documents\report.docx", false)]
    [InlineData(@"C:\Users\you", false)]
    [InlineData(@"C:\Users\you\AppData\Local\Temp\other\file.txt", false)]
    [InlineData(@"C:\Users\you\AppData\Local\Temp\ByteBough-Playground\photo.jpg", false)]
    [InlineData(@"D:\ByteBough-Playground\photo.jpg", false)]
    public void Development_lock_allows_only_the_playground_and_test_folders(string path, bool allowed) =>
        Assert.Equal(allowed, Development.Allows(path));

    [Theory]
    [InlineData(@"C:\Users\you\ByteBough-Playground\..\Documents\report.docx")]
    [InlineData(@"C:\Users\you\ByteBough-Playground\Documents\..\..\Documents")]
    [InlineData(@"C:\Users\you\ByteBough-Playground\.\..\Documents")]
    [InlineData(@"C:\Users\you\ByteBough-Playground\..")]
    [InlineData(@"C:\Users\you\ByteBough-Playground-evil\photo.jpg")]
    [InlineData(@"C:\Users\you\ByteBough-Playground-evil")]
    [InlineData(@"C:\Users\you\ByteBough-Playground/../Documents/report.docx")]
    [InlineData(@"\\?\C:\Users\you\ByteBough-Playground\..\Documents")]
    [InlineData(@"\\server\share\ByteBough-Playground\photo.jpg")]
    [InlineData(@"ByteBough-Playground\photo.jpg")]
    [InlineData(@"C:\Users\you\AppData\Local\Temp\ByteBough.Tests\..\..\..\Documents")]
    [InlineData("")]
    public void Development_lock_refuses_a_sneaky_path(string path) => Assert.False(Development.Allows(path));

    [Theory]
    [InlineData(@"C:\Users\you\Documents\report.docx")]
    [InlineData(@"D:\Games\old.iso")]
    [InlineData(@"C:\Users\you\ByteBough-Playground\photo.jpg")]
    public void No_lock_allows_any_path(string path) => Assert.True(CleanupLock.None.Allows(path));
}
