using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>Files with exactly the same contents: the copy to keep, and the copies that could go.</summary>
/// <param name="SizeEach">The kept copy's size on disk; each removed copy frees about this much.</param>
public sealed record DuplicateGroup(long SizeEach, ScanNode Keep, IReadOnlyList<ScanNode> Remove)
{
    public long BytesSaved => SizeEach * Remove.Count;
}

/// <summary>How far the duplicate search has got. <see cref="BytesToHash"/> shrinks as files drop out early.</summary>
public readonly record struct DuplicateProgress(long BytesHashed, long BytesToHash);
