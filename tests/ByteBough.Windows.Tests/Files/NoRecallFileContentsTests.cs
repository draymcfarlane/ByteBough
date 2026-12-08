using ByteBough.Windows.Files;

namespace ByteBough.Windows.Tests.Files;

public class NoRecallFileContentsTests
{
    [Fact]
    public void Reads_a_temp_file()
    {
        using var temp = new TempFolder();
        var path = temp.PathOf("photo.jpg");
        var bytes = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 31)).ToArray();
        File.WriteAllBytes(path, bytes);

        using var stream = new NoRecallFileContents().OpenRead(path);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);

        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public void Can_jump_to_the_end_of_the_file()
    {
        using var temp = new TempFolder();
        var path = temp.PathOf("big.bin");
        var bytes = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
        File.WriteAllBytes(path, bytes);

        using var stream = new NoRecallFileContents().OpenRead(path);
        stream.Seek(-10, SeekOrigin.End);
        var tail = new byte[10];
        stream.ReadExactly(tail);

        Assert.Equal(bytes[^10..], tail);
    }

    [Fact]
    public void Missing_file_is_an_IOException()
    {
        using var temp = new TempFolder();

        Assert.ThrowsAny<IOException>(() => new NoRecallFileContents().OpenRead(temp.PathOf("not-here.bin")));
    }
}
