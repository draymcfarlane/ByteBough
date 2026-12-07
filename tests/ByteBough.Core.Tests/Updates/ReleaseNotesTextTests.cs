using ByteBough.Core.Updates;

namespace ByteBough.Core.Tests.Updates;

public class ReleaseNotesTextTests
{
    [Fact]
    public void GitHub_notes_become_plain_text()
    {
        const string markdown =
            "<!-- Release notes generated using configuration in .github/release.yml -->\r\n" +
            "## What's Changed\r\n" +
            "* Add the **update** checker by @draymcfarlane in https://github.com/draymcfarlane/ByteBough/pull/1\r\n" +
            "- See [the docs](https://example.com/docs) and `README.md`\r\n" +
            "\r\n\r\n\r\n" +
            "**Full Changelog**: https://github.com/draymcfarlane/ByteBough/compare/v0.1.0...v0.1.1\r\n";

        Assert.Equal(
            "What's Changed\n" +
            "• Add the update checker by @draymcfarlane in https://github.com/draymcfarlane/ByteBough/pull/1\n" +
            "• See the docs and README.md\n" +
            "\n" +
            "Full Changelog: https://github.com/draymcfarlane/ByteBough/compare/v0.1.0...v0.1.1",
            ReleaseNotesText.ToPlainText(markdown));
    }

    [Fact]
    public void Ordinary_text_is_left_alone()
    {
        Assert.Equal("Scans are 2 * faster_now.", ReleaseNotesText.ToPlainText("Scans are 2 * faster_now."));
        Assert.Equal("", ReleaseNotesText.ToPlainText("  \n "));
    }
}
