using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

internal static class CloudFiles
{
    // Offline, FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: the file's
    // contents live in the cloud, so reading it would download it and removing it frees nothing here.
    private const FileAttributes OnlineOnly = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

    public static bool IsOnlineOnly(ScanNode node) => (node.Attributes & OnlineOnly) != 0;
}
