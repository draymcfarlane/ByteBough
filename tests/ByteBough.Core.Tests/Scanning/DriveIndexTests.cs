using ByteBough.Core.Scanning;
using ByteBough.Core.Tests.Fakes;
using static ByteBough.Core.Tests.Fakes.TestScan;

namespace ByteBough.Core.Tests.Scanning;

public class DriveIndexTests
{
    private const long MB = 1024 * 1024;
    private const ulong Root = 5;

    private static readonly DateTime Written = new(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);
    private static readonly DateTime Opened = new(2026, 7, 8, 9, 10, 11, DateTimeKind.Utc);

    private static IndexRecord Folder(ulong id, ulong parent, string name) =>
        new(id, parent, name, IsFolder: true, 0, 0, FileAttributes.Directory, 0, Written, Opened);

    private static IndexRecord File(ulong id, ulong parent, string name, long size, long? allocated = null) =>
        new(id, parent, name, IsFolder: false, size, allocated ?? size, FileAttributes.Archive, 0, Written, Opened);

    // C:\Users\{b.txt, A.txt, cache\}, and C:\pagefile.sys
    private static DriveIndex Sample() => new(@"C:\", Root,
    [
        Folder(10, Root, "Users"),
        File(11, 10, "b.txt", 2 * MB),
        File(12, 10, "A.txt", 100, allocated: 4096),
        Folder(13, 10, "cache"),
        File(14, Root, "pagefile.sys", 8 * MB),
    ]);

    [Fact]
    public void Lists_a_folders_children_from_the_index()
    {
        var index = Sample();

        var users = index.Read(@"C:\Users");

        Assert.False(users.CouldNotRead);
        // Name order, ignoring case: a scan's tree doesn't depend on the order the index happened to hold.
        Assert.Equal(["A.txt", "b.txt", "cache"], users.Entries.Select(e => e.Name));
        Assert.Equal(new DirectoryEntry("A.txt", false, 100, 4096, FileAttributes.Archive, 0, Written, Opened, 12), users.Entries[0]);
        Assert.Equal(new DirectoryEntry("cache", true, 0, 0, FileAttributes.Directory, 0, Written, Opened, 13), users.Entries[2]);
        Assert.Equal(["pagefile.sys", "Users"], index.Read(@"C:\").Entries.Select(e => e.Name));
        Assert.Equal(5, index.Count);
    }

    [Theory]
    [InlineData(@"c:\USERS")]
    [InlineData(@"C:\Users\")]
    [InlineData(@"c:\users\")]
    public void Paths_are_matched_without_case(string path)
    {
        Assert.Equal(["A.txt", "b.txt", "cache"], Sample().Read(path).Entries.Select(e => e.Name));
    }

    [Fact]
    public async Task A_folder_inside_itself_is_left_out()
    {
        // NTFS's root folder record names itself "." with itself as parent. Listed, the walk would never end.
        var index = new DriveIndex(@"C:\", Root, [Folder(Root, Root, "."), Folder(10, Root, "Users"), Folder(11, 11, "loop")]);

        Assert.Equal(["Users"], index.Read(@"C:\").Entries.Select(e => e.Name));

        var session = DirectoryWalker.Start(new ScanRequest(@"C:\", null, 4), new StubLabeler(),
            _ => Task.FromResult(new ReaderChoice(index, ScanMethod.Fast, null)), CancellationToken.None);
        Assert.Equal(ScanOutcome.Completed, await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(1, session.Root.FolderCount);
    }

    [Fact]
    public async Task A_folder_that_leads_back_up_is_left_out()
    {
        // A damaged index: "back" claims the root's ID, and "twin" claims "y"'s. Entered, the walk would go round
        // C:\a\back\a\back… forever. Each folder ID is entered once; a second folder with it is left out.
        var index = new DriveIndex(@"C:\", Root,
        [
            Folder(10, Root, "a"),
            Folder(Root, 10, "back"),
            Folder(11, Root, "y"),
            Folder(11, 10, "twin"),
            File(12, 11, "f.bin", MB),
        ]);

        Assert.Empty(index.Read(@"C:\a").Entries);
        Assert.Equal(["f.bin"], index.Read(@"C:\y").Entries.Select(e => e.Name));
        Assert.Equal(3, index.Count);

        var session = DirectoryWalker.Start(new ScanRequest(@"C:\", null, 4), new StubLabeler(),
            _ => Task.FromResult(new ReaderChoice(index, ScanMethod.Fast, null)), CancellationToken.None);
        Assert.Equal(ScanOutcome.Completed, await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(2, session.Root.FolderCount);
        Assert.Equal(MB, session.Root.SizeOnDisk);
    }

    [Fact]
    public void An_empty_folder_is_read_not_missing()
    {
        var cache = Sample().Read(@"C:\Users\cache");

        Assert.False(cache.CouldNotRead);
        Assert.Empty(cache.Entries);
    }

    [Theory]
    [InlineData(@"C:\Nope")]
    [InlineData(@"C:\Users\Nope")]
    [InlineData(@"C:\Users\b.txt")]   // a file isn't a folder
    [InlineData(@"D:\Users")]          // another drive
    [InlineData(@"C:\UsersX")]
    [InlineData(@"\\server\share")]
    [InlineData("")]
    public void A_path_not_in_the_index_could_not_be_read(string path)
    {
        var listing = Sample().Read(path);

        Assert.True(listing.CouldNotRead);
        Assert.Empty(listing.Entries);
    }

    [Fact]
    public async Task A_hard_linked_file_is_listed_in_each_folder_with_one_file_id()
    {
        var index = new DriveIndex(@"C:\", Root,
        [
            Folder(10, Root, "WinSxS"),
            Folder(20, Root, "System32"),
            File(30, 10, "a.dll", 5 * MB),
            File(30, 20, "a.dll", 5 * MB),
        ]);

        Assert.Equal(30UL, Assert.Single(index.Read(@"C:\WinSxS").Entries).FileId);
        Assert.Equal(30UL, Assert.Single(index.Read(@"C:\System32").Entries).FileId);

        // Walked, the file's space counts once, as with the standard reader.
        var session = DirectoryWalker.Start(new ScanRequest(@"C:\", null, 4), new StubLabeler(),
            _ => Task.FromResult(new ReaderChoice(index, ScanMethod.Fast, null)), CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(5 * MB, session.Root.SizeOnDisk);
    }

    [Fact]
    public void Folders_whose_names_differ_only_in_case_are_told_apart()
    {
        // A case-sensitive folder (made by WSL, say) can hold both "Foo" and "foo".
        var index = new DriveIndex(@"C:\", Root,
        [
            Folder(10, Root, "src"),
            Folder(11, 10, "Foo"),
            File(12, 11, "upper.txt", 100),
            Folder(13, 10, "foo"),
            File(14, 13, "lower.txt", 100),
        ]);

        Assert.Equal("upper.txt", Assert.Single(index.Read(@"C:\src\Foo").Entries).Name);
        Assert.Equal("lower.txt", Assert.Single(index.Read(@"C:\src\foo").Entries).Name);
        Assert.Equal("upper.txt", Assert.Single(index.Read(@"C:\SRC\Foo").Entries).Name); // any case still finds "src"
    }

    [Fact]
    public async Task A_folder_scan_starts_below_the_drive_root()
    {
        var drive = new FakeDrive().File(@"Users\you\a.bin", 3 * MB).File(@"Users\you\b\c.bin", 1 * MB).File(@"Other\x.bin", 7 * MB);
        var index = new DriveIndex(drive.Root, FakeDrive.RootId, drive.IndexRecords());

        var session = DirectoryWalker.Start(new ScanRequest(@"C:\Users\you", null, 4), new StubLabeler(),
            _ => Task.FromResult(new ReaderChoice(index, ScanMethod.Fast, null)), CancellationToken.None);
        var outcome = await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(ScanOutcome.Completed, outcome);
        Assert.Equal(4 * MB, session.Root.SizeOnDisk);
        Assert.Equal(1 * MB, Find(session.Root, @"b\c.bin").SizeOnDisk);
        Assert.False(session.Root.CouldNotRead);
    }

    [Fact]
    public void Reading_from_many_threads_gives_the_same_listings()
    {
        var drive = new FakeDrive();
        for (var i = 0; i < 40; i++)
        {
            for (var j = 0; j < 25; j++)
            {
                drive.File($@"f{i}\g{j % 5}\file{j}.bin", (i * 100) + j);
            }
        }

        var index = new DriveIndex(drive.Root, FakeDrive.RootId, drive.IndexRecords());
        var paths = drive.FolderPaths;
        var expected = paths.ToDictionary(p => p, p => index.Read(p).Entries.ToArray());

        var mismatches = 0;
        Parallel.For(0, paths.Count * 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var path = paths[i % paths.Count];
            if (!index.Read(path).Entries.SequenceEqual(expected[path]))
            {
                Interlocked.Increment(ref mismatches);
            }
        });

        Assert.Equal(0, mismatches);
        Assert.Equal(paths.Count, expected.Count(e => e.Value.Length > 0));
    }
}
