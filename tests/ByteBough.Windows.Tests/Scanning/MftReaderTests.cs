using System.IO.Pipes;
using System.Runtime.InteropServices;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Scanning;

namespace ByteBough.Windows.Tests.Scanning;

/// <summary>
/// The real drive. Reading a drive's file table needs admin, so most of these run only elevated
/// (GitHub's Windows runner is admin; locally, run <c>dotnet test</c> from an elevated prompt).
/// They only read: nothing on the drive is changed except the temporary test folder.
/// </summary>
public partial class MftReaderTests
{
    private const string NeedsAdmin = "Run elevated to test reading the drive index.";
    private const string CompactedFile = @"a\b\compacted.txt";
    private static readonly string SystemDrive = Path.GetPathRoot(Environment.SystemDirectory)!;

    [Theory]
    [InlineData("NTFS", DriveType.Fixed, true)]
    [InlineData("NTFS", DriveType.Removable, true)]
    [InlineData("ntfs", DriveType.Fixed, true)]
    [InlineData("FAT32", DriveType.Removable, false)]
    [InlineData("exFAT", DriveType.Removable, false)]
    [InlineData("ReFS", DriveType.Fixed, false)]
    [InlineData("NTFS", DriveType.Network, false)]
    [InlineData("NTFS", DriveType.CDRom, false)]
    [InlineData("NTFS", DriveType.Ram, false)]
    [InlineData("", DriveType.Fixed, false)]
    public void Can_read_NTFS_but_not_FAT_or_network(string fileSystem, DriveType type, bool expected) =>
        Assert.Equal(expected, MftReader.CanRead(fileSystem, type));

    [Fact]
    public void Without_admin_the_index_is_access_denied()
    {
        Assert.SkipWhen(Elevation.IsElevated, "Runs only without admin.");

        var (written, read) = ReadIndex(SystemDrive);

        Assert.Equal(DriveIndexStatus.AccessDenied, written);
        Assert.Equal(DriveIndexStatus.AccessDenied, read.Status);
        Assert.Null(read.Index);
    }

    [Fact]
    public void A_drive_that_isnt_there_fails_with_a_reason()
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var missing = "ZYXWVUTSRQPONMLKJIHG".First(letter => !used.Contains(letter));

        var (written, read) = ReadIndex($"{missing}:\\");

        Assert.Equal(DriveIndexStatus.Failed, written);
        Assert.Equal(DriveIndexStatus.Failed, read.Status);
        Assert.False(string.IsNullOrWhiteSpace(read.Message));
    }

    [Fact]
    public void A_network_folder_is_not_supported()
    {
        var (written, read) = ReadIndex(@"\\server\share\");

        Assert.Equal(DriveIndexStatus.NotSupported, written);
        Assert.Equal(DriveIndexStatus.NotSupported, read.Status);
    }

    [Fact]
    public void Reads_the_system_drive_index()
    {
        Assert.SkipUnless(Elevation.IsElevated, NeedsAdmin);

        var (written, read) = ReadIndex(SystemDrive);

        Assert.Equal(DriveIndexStatus.Ok, written);
        var index = Assert.IsType<DriveIndex>(read.Index);
        Assert.True(index.Count > 10_000, $"only {index.Count} names");
        // The top folder lists what the standard reader lists: NTFS's own files ($MFT, $Extend...) stay out.
        var fromIndex = index.Read(SystemDrive).Entries.Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase);
        var standard = new Win32DirectoryReader().Read(SystemDrive).Entries.Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(standard, fromIndex);
        Assert.Contains("Windows", fromIndex);
    }

    [Fact]
    public void Index_matches_the_standard_scan_for_a_temp_tree()
    {
        Assert.SkipUnless(Elevation.IsElevated, NeedsAdmin);
        using var temp = new TempFolder();
        temp.File(@"tree\empty.txt");
        temp.File(@"tree\small.txt", 10);
        temp.File(@"tree\a\medium.bin", 5000);
        temp.File(@"tree\a\b\large.bin", (3 * 1024 * 1024) + 17);
        temp.File(@"tree\a\b\c\deep.txt", 700);
        temp.HardLink(@"tree\linked.bin", @"tree\a\medium.bin");
        temp.HardLink(@"tree\a\b\c\linked again.bin", @"tree\a\medium.bin");
        temp.Folder(@"tree\empty folder");
        temp.Junction(@"tree\junction", @"tree\a");
        temp.Compressed(@"tree\a\compressed.txt", 256 * 1024);
        temp.Compacted($@"tree\{CompactedFile}", 512 * 1024);
        var tree = temp.PathOf("tree");

        var (written, read) = ReadIndex(Path.GetPathRoot(tree)!);

        Assert.Equal(DriveIndexStatus.Ok, written);
        var fromIndex = Walk(Assert.IsType<DriveIndex>(read.Index), tree);
        var fromStandard = Walk(new Win32DirectoryReader(), tree);
        Assert.Equal(fromStandard.Select(e => e.Path), fromIndex.Select(e => e.Path));
        foreach (var (standard, index) in fromStandard.Zip(fromIndex))
        {
            Assert.Equal(
                (standard.Path, standard.Entry.IsFolder, standard.Entry.LogicalSize, standard.Entry.FileId, standard.Entry.ReparseTag),
                (index.Path, index.Entry.IsFolder, index.Entry.LogicalSize, index.Entry.FileId, index.Entry.ReparseTag));
            if (!standard.Entry.IsFolder)
            {
                // A folder's time in its parent's listing is a copy Windows updates late; the file index has the real one.
                Assert.Equal(standard.Entry.LastWriteUtc, index.Entry.LastWriteUtc);
            }

            if (standard.Path == CompactedFile)
            {
                continue; // checked below: folder listings say a compacted file takes no room
            }

            Assert.True(Math.Abs(standard.Entry.AllocatedSize - index.Entry.AllocatedSize) <= standard.Entry.AllocatedSize / 100,
                $"{standard.Path}: allocated {standard.Entry.AllocatedSize} by the standard reader, {index.Entry.AllocatedSize} in the index");
        }

        var medium = fromIndex.Single(e => e.Path == @"a\medium.bin").Entry.FileId;
        Assert.Equal(3, fromIndex.Count(e => e.Entry.FileId == medium));
        var compressed = fromIndex.Single(e => e.Path == @"a\compressed.txt").Entry;
        Assert.True(compressed.AllocatedSize < compressed.LogicalSize, $"compressed file takes {compressed.AllocatedSize} bytes");
        // The room a compacted file really takes, as Explorer's "Size on disk" shows it. Folder listings say 0.
        var compacted = fromIndex.Single(e => e.Path == CompactedFile).Entry;
        Assert.Equal(CompressedFileSize(Path.Combine(tree, CompactedFile)), compacted.AllocatedSize);
        Assert.InRange(compacted.AllocatedSize, 1, compacted.LogicalSize - 1);
        Assert.DoesNotContain(fromIndex, e => e.Path.StartsWith(@"junction\", StringComparison.Ordinal));
    }

    /// <summary>Writes the drive's index into a pipe on one thread and reads it on this one, as ByteBough and its helper do.</summary>
    private static (DriveIndexStatus Written, DriveIndexReadResult Read) ReadIndex(string volumeRoot)
    {
        using var server = new AnonymousPipeServerStream(PipeDirection.In);
        var client = new AnonymousPipeClientStream(PipeDirection.Out, server.ClientSafePipeHandle);
        var writing = Task.Run(() =>
        {
            using (client)
            {
                return MftReader.WriteTo(volumeRoot, new DriveIndexWriter(client), CancellationToken.None);
            }
        });

        var read = DriveIndexStream.Read(server, volumeRoot, CancellationToken.None);
        server.Dispose(); // if the reader stopped early, the writer gets a broken pipe instead of waiting forever
        return (writing.GetAwaiter().GetResult(), read);
    }

    private static long CompressedFileSize(string path)
    {
        var low = GetCompressedFileSize(path, out var high);
        Assert.False(low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0, "GetCompressedFileSize failed");
        return ((long)high << 32) | low;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetCompressedFileSize(string fileName, out uint fileSizeHigh);

    private static List<(string Path, DirectoryEntry Entry)> Walk(IDirectoryReader reader, string folder)
    {
        var found = new List<(string, DirectoryEntry)>();
        void Visit(string path, string relative)
        {
            var listing = reader.Read(path);
            Assert.False(listing.CouldNotRead, $"couldn't read {relative}");
            foreach (var entry in listing.Entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                var child = relative.Length == 0 ? entry.Name : $@"{relative}\{entry.Name}";
                found.Add((child, entry));
                if (entry.IsFolder && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    Visit(Path.Combine(path, entry.Name), child);
                }
            }
        }

        Visit(folder, "");
        return found;
    }
}
