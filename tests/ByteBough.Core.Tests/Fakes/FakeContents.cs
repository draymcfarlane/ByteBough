using ByteBough.Core.Suggestions;

namespace ByteBough.Core.Tests.Fakes;

/// <summary>
/// File contents for the duplicate finder, by full path. Paths marked online-only throw if opened at all,
/// so a test fails loudly if the finder would have downloaded one. Unreadable paths throw IOException,
/// like a locked or access-denied file.
/// </summary>
internal sealed class FakeContents : IFileContents
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _onlineOnly = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unreadable = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every path opened, in order.</summary>
    public List<string> Opened { get; } = [];

    public FakeContents Add(string path, byte[] bytes)
    {
        _files[path] = bytes;
        return this;
    }

    public FakeContents OnlineOnly(string path)
    {
        _onlineOnly.Add(path);
        return this;
    }

    public FakeContents Unreadable(string path)
    {
        _unreadable.Add(path);
        return this;
    }

    public Stream OpenRead(string path)
    {
        if (_onlineOnly.Contains(path))
        {
            throw new InvalidOperationException($"{path} is online-only: opening it would download it.");
        }

        Opened.Add(path);
        if (_unreadable.Contains(path))
        {
            throw new IOException($"{path} is in use.");
        }

        return new MemoryStream(_files[path], writable: false);
    }

    /// <summary>Repeatable bytes: the same seed always gives the same contents.</summary>
    public static byte[] Bytes(long size, int seed)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }
}
