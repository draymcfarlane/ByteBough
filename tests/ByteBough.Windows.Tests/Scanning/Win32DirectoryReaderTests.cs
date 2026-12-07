using System.Security.AccessControl;
using System.Security.Principal;
using ByteBough.Windows.Scanning;

namespace ByteBough.Windows.Tests.Scanning;

public class Win32DirectoryReaderTests
{
    private readonly Win32DirectoryReader _reader = new();

    [Fact]
    public void Reads_names_sizes_and_folders()
    {
        using var temp = new TempFolder();
        temp.File("empty.txt");
        temp.File("small.txt", 10);
        temp.File("large.bin", 100 * 1024);
        temp.Folder("sub");

        var listing = _reader.Read(temp.Root);

        Assert.False(listing.CouldNotRead);
        Assert.Equal(["empty.txt", "large.bin", "small.txt", "sub"], listing.Entries.Select(e => e.Name).Order());
        var large = listing.Entries.Single(e => e.Name == "large.bin");
        Assert.False(large.IsFolder);
        Assert.Equal(100 * 1024, large.LogicalSize);
        Assert.True(large.AllocatedSize >= 100 * 1024, $"allocated {large.AllocatedSize}");
        Assert.NotEqual(0UL, large.FileId);
        Assert.True(large.LastWriteUtc > DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal(10, listing.Entries.Single(e => e.Name == "small.txt").LogicalSize);
        Assert.True(listing.Entries.Single(e => e.Name == "sub").IsFolder);
    }

    [Fact]
    public void Path_longer_than_260_characters_is_read()
    {
        using var temp = new TempFolder();
        var deep = string.Join('\\', Enumerable.Repeat(new string('d', 50), 6));
        temp.File(deep + @"\deep.txt", 5);
        var folder = temp.PathOf(deep);
        Assert.True(folder.Length > 260);

        var listing = _reader.Read(folder);

        Assert.False(listing.CouldNotRead);
        Assert.Equal("deep.txt", Assert.Single(listing.Entries).Name);
    }

    [Fact]
    public void Odd_names_are_read_exactly()
    {
        using var temp = new TempFolder();
        // Plain Windows paths drop a trailing dot or space; the \\?\ prefix keeps them.
        File.WriteAllBytes(@"\\?\" + temp.PathOf("trailing dot."), [1]);
        File.WriteAllBytes(@"\\?\" + temp.PathOf("trailing space "), [1]);
        temp.File("résumé 📄.txt", 1);

        var listing = _reader.Read(temp.Root);

        Assert.Equal(["résumé 📄.txt", "trailing dot.", "trailing space "], listing.Entries.Select(e => e.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Folder_with_deny_ACL_is_CouldNotRead()
    {
        using var temp = new TempFolder();
        var locked = temp.Folder("locked");
        temp.File(@"locked\secret.txt", 1);
        var folder = new DirectoryInfo(locked);
        var denyList = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var acl = folder.GetAccessControl();
        acl.AddAccessRule(denyList);
        folder.SetAccessControl(acl);
        try
        {
            var listing = _reader.Read(locked);

            Assert.True(listing.CouldNotRead);
            Assert.Empty(listing.Entries);
        }
        finally
        {
            // Put the permissions back so TempFolder can delete the folder.
            acl = folder.GetAccessControl();
            acl.RemoveAccessRule(denyList);
            folder.SetAccessControl(acl);
        }
    }

    [Fact]
    public void Missing_folder_is_CouldNotRead_not_an_exception()
    {
        using var temp = new TempFolder();

        var listing = _reader.Read(temp.PathOf("not here"));

        Assert.True(listing.CouldNotRead);
        Assert.Empty(listing.Entries);
    }

    [Fact]
    public void Empty_folder_is_read_with_no_entries()
    {
        using var temp = new TempFolder();

        var listing = _reader.Read(temp.Root);

        Assert.False(listing.CouldNotRead);
        Assert.Empty(listing.Entries);
    }

    [Fact]
    public void Folder_with_more_entries_than_one_buffer_holds_is_read_completely()
    {
        using var temp = new TempFolder();
        // About 120 bytes per entry, so 2,000 entries need several 64 KB buffers.
        for (var i = 0; i < 2_000; i++)
        {
            temp.File($"file-{i:0000}-with-a-longer-name.txt");
        }

        var listing = _reader.Read(temp.Root);

        Assert.Equal(2_000, listing.Entries.Count);
        Assert.Equal(2_000, listing.Entries.Select(e => e.Name).Distinct().Count());
    }
}
