using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Fakes;

/// <summary>Scans a <see cref="FakeDrive"/> to the end and finds nodes in the result.</summary>
internal static class TestScan
{
    public static async Task<ScanNode> RootOf(FakeDrive drive, ILabeler? labeler = null, long? expectedBytes = null,
        IReadOnlyList<string>? neverScan = null)
    {
        var session = new DirectoryWalker(drive, labeler ?? new StubLabeler())
            .Start(new ScanRequest(drive.Root, expectedBytes, 4) { NeverScan = neverScan ?? [] }, CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        return session.Root;
    }

    /// <summary>The node at <paramref name="relativePath"/> under <paramref name="root"/>, e.g. @"Users\you".</summary>
    public static ScanNode Find(ScanNode root, string relativePath)
    {
        var node = root;
        foreach (var name in relativePath.Split('\\'))
        {
            node = node.Children.Single(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }
}
