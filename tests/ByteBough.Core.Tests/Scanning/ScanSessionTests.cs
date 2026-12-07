using ByteBough.Core.Scanning;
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

        var session = ScanSession.FromSaved(new ScanRequest(@"C:\", ExpectedBytes: null, MaxParallelism: 1), root, outcome);

        Assert.Same(root, session.Root);
        Assert.True(session.Completion.IsCompletedSuccessfully);
        Assert.Equal(outcome, await session.Completion);
        var progress = session.GetProgress();
        Assert.Equal(2, progress.Files);
        Assert.Equal(2, progress.Folders);
        Assert.Equal(root.SizeOnDisk, progress.BytesFound);
    }
}
