using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Scanning;

public class ScanSessionTests
{
    [Theory]
    [InlineData(ScanOutcome.Completed)]
    [InlineData(ScanOutcome.Cancelled)]
    public async Task Saved_session_is_finished_with_its_outcome_and_totals(ScanOutcome outcome)
    {
        var root = await TestScan.RootOf(new FakeDrive().File(@"Users\you\a.txt", 4096).File(@"Users\b.txt", 8192));

        var session = ScanSession.FromSaved(new ScanRequest(@"C:\", ExpectedBytes: null, MaxParallelism: 1), root, outcome, DateTime.UtcNow);

        Assert.Same(root, session.Root);
        Assert.True(session.Completion.IsCompletedSuccessfully);
        Assert.Equal(outcome, await session.Completion);
        var progress = session.GetProgress();
        Assert.Equal(2, progress.Files);
        Assert.Equal(2, progress.Folders);
        Assert.Equal(root.SizeOnDisk, progress.BytesFound);
    }

    // Clean-up needs a scan that read everything: a cancelled scan leaves queued folders empty, so they
    // look small and selectable even when they hold System items.
    [Fact]
    public async Task Only_a_completed_scan_is_fully_scanned()
    {
        var root = await TestScan.RootOf(new FakeDrive().File(@"Users\you\a.txt", 4096));
        var request = new ScanRequest(@"C:\", ExpectedBytes: null, MaxParallelism: 1);

        Assert.True(ScanSession.FromSaved(request, root, ScanOutcome.Completed, DateTime.UtcNow).IsFullyScanned);
        Assert.False(ScanSession.FromSaved(request, root, ScanOutcome.Cancelled, DateTime.UtcNow).IsFullyScanned);

        var running = new TaskCompletionSource<ScanOutcome>();
        Assert.False(new ScanSession(request, root) { Completion = running.Task }.IsFullyScanned);
        Assert.False(new ScanSession(request, root) { Completion = Task.FromException<ScanOutcome>(new IOException("disk gone")) }.IsFullyScanned);
        Assert.False(new ScanSession(request, root) { Completion = Task.FromCanceled<ScanOutcome>(new CancellationToken(canceled: true)) }.IsFullyScanned);
    }

    [Fact]
    public async Task A_scan_is_dated_when_it_finishes()
    {
        var before = DateTime.UtcNow;
        var root = await TestScan.RootOf(new FakeDrive().File(@"Users\you\a.txt", 4096));
        var request = new ScanRequest(@"C:\", ExpectedBytes: null, MaxParallelism: 1);
        var savedDate = new DateTime(2026, 11, 2, 8, 30, 0, DateTimeKind.Utc);

        Assert.Equal(savedDate, ScanSession.FromSaved(request, root, ScanOutcome.Completed, savedDate).ScannedUtc);

        var drive = new FakeDrive().File(@"Users\you\a.txt", 4096);
        var session = new DirectoryWalker(drive, new StubLabeler())
            .Start(new ScanRequest(drive.Root, ExpectedBytes: null, MaxParallelism: 1), CancellationToken.None);
        await session.Completion;
        Assert.InRange(session.ScannedUtc!.Value, before, DateTime.UtcNow);
        Assert.Equal(session.ScannedUtc, ScanResultHeader.For(session).ScannedUtc);
    }
}
