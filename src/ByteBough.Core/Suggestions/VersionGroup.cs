using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>Files in one folder whose names suggest they're versions of the same file.</summary>
/// <param name="Older">Every version but the newest, oldest first.</param>
public sealed record VersionGroup(string Folder, ScanNode Newest, IReadOnlyList<ScanNode> Older)
{
    public long BytesSaved => Older.Sum(n => n.SizeOnDisk);
}
