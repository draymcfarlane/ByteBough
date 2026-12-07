using ByteBough.Core.Updates;

namespace ByteBough.Core.Tests.Updates;

public class Sha256FileTests
{
    // The SHA-256 of zero bytes.
    private const string Hash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    [Theory]
    [InlineData(Hash + "  ByteBough-Setup.exe\n")]
    [InlineData(Hash + " *ByteBough-Setup.exe")]
    public void Reads_the_hash_from_sha256sum_output(string text)
    {
        Assert.Equal(Hash, Sha256File.ParseHash(text));
    }

    [Fact]
    public void Reads_a_bare_hash_in_either_case()
    {
        Assert.Equal(Hash, Sha256File.ParseHash(Hash.ToUpperInvariant()));
        Assert.Equal(Hash, Sha256File.ParseHash("  " + Hash + "\r\n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b85")]
    [InlineData(Hash + "0")]
    [InlineData("g3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("<html>Not Found</html>")]
    public void Wrong_length_or_letters_give_no_hash(string text)
    {
        Assert.Null(Sha256File.ParseHash(text));
    }
}
