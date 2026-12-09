using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Scanning;

namespace ByteBough.Windows.Tests.Scanning;

/// <summary>
/// Fast scan's admin helper and its pipe. A fake launcher runs the helper's side on a thread in this process
/// instead of starting ByteBough again as admin, so none of this needs admin or touches a real drive's index.
/// </summary>
public class IndexHelperTests
{
    private const ulong RootId = 0x0005000000000005;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly DateTime Time = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly IndexRecord Docs = new(100, RootId, "Docs", IsFolder: true, 0, 0, FileAttributes.Directory, 0, Time, Time);
    private static readonly IndexRecord Notes = new(101, 100, "notes.txt", IsFolder: false, 1000, 4096, FileAttributes.Archive, 0, Time, Time);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_index_arrives_through_the_pipe()
    {
        var launcher = new FakeLauncher(SmallIndex);
        var client = new IndexHelperClient(launcher);

        var first = await client.ReadIndexAsync(@"C:\", Ct);
        var second = await client.ReadIndexAsync(@"D:\", Ct);

        Assert.Equal(DriveIndexStatus.Ok, first.Status);
        var docs = first.Index!.Read(@"C:\Docs");
        Assert.False(docs.CouldNotRead);
        Assert.Equal("notes.txt", Assert.Single(docs.Entries).Name);
        Assert.Equal(DriveIndexStatus.Ok, second.Status);

        Assert.Equal(new[] { @"C:\", @"D:\" }, launcher.Asked);
        Assert.Equal(1, launcher.Starts); // one helper answers both
        Assert.Matches(@"^--index-helper ByteBough-index-[0-9a-f]{32} \d+$", launcher.Arguments);

        client.Dispose();
        Assert.Equal(0, await launcher.HostExit.WaitAsync(Wait, Ct)); // closing the pipe ends the helper
    }

    [Fact]
    public async Task A_connection_from_another_process_is_refused()
    {
        // The helper ByteBough started says it's one process; whatever connected to the pipe is another.
        var launcher = new FakeLauncher(SmallIndex) { ReportedProcessId = Environment.ProcessId + 4 };
        using var client = new IndexHelperClient(launcher);

        var result = await client.ReadIndexAsync(@"C:\", Ct);

        Assert.Equal(DriveIndexStatus.Failed, result.Status);
        Assert.Null(result.Index);
        Assert.Empty(launcher.Asked); // it was never asked for anything
        await launcher.HostExit.WaitAsync(Wait, Ct); // and it was cut off
    }

    [Fact]
    public async Task The_helper_refuses_anything_but_a_drive_root()
    {
        var asked = new ConcurrentQueue<string>();
        var (pipe, host) = await StartHostAsync(Environment.ProcessId, (root, writer, ct) =>
        {
            asked.Enqueue(root);
            return SmallIndex(root, writer, ct);
        });

        using (pipe)
        {
            foreach (var request in new[] { @"INDEX C:\Windows", @"INDEX \\server\share", @"INDEX ..\x", "INDEX C:", @"index C:\", "", @"INDEX C:\ " })
            {
                var refused = await AskAsync(pipe, request);
                Assert.Equal(DriveIndexStatus.Failed, refused.Status);
                Assert.NotNull(refused.Message);
            }

            Assert.Empty(asked);
            Assert.Equal(DriveIndexStatus.Ok, (await AskAsync(pipe, @"INDEX C:\")).Status); // still serving
        }

        Assert.Equal(0, await host.WaitAsync(Wait, Ct));
    }

    [Fact]
    public async Task The_helper_stops_when_its_parent_is_gone()
    {
        using var parent = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 >nul")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        var (pipe, host) = await StartHostAsync(parent.Id, SmallIndex);

        using (pipe)
        {
            await Task.Delay(200, Ct);
            Assert.False(host.IsCompleted); // waiting for requests while ByteBough runs

            parent.Kill(entireProcessTree: true);
            Assert.Equal(0, await host.WaitAsync(Wait, Ct));
        }

        // Started after ByteBough is gone, it doesn't wait for a connection at all.
        await parent.WaitForExitAsync(Ct);
        Assert.Equal(1, IndexHelperHost.Run("ByteBough-index-" + Guid.NewGuid().ToString("N"), parent.Id));
    }

    [Fact]
    public async Task When_the_helper_dies_mid_index_the_scan_falls_back_with_a_note()
    {
        var launcher = new FakeLauncher(DiesAfterTheHeader);
        using var client = new IndexHelperClient(launcher);
        var scanner = new FastScanner(client, _ => true, new EmptyReader());

        var first = await ScanAsync(scanner, @"C:\");

        Assert.Equal(ScanMethod.Standard, first.Method);
        Assert.Equal(FastScanWording.Failed, first.MethodNote);

        // The next fast scan starts a new helper (which means asking for admin again).
        launcher.Index = SmallIndex;
        var second = await ScanAsync(scanner, @"C:\");

        Assert.Equal(ScanMethod.Fast, second.Method);
        Assert.Null(second.MethodNote);
        Assert.Equal(1, second.Root.FileCount);
        Assert.Equal(2, launcher.Starts);
    }

    [Fact]
    public async Task Saying_no_falls_back_and_is_not_asked_again_this_run()
    {
        var launcher = new FakeLauncher(SmallIndex) { Answer = HelperStart.Declined };
        using var client = new IndexHelperClient(launcher);
        var scanner = new FastScanner(client, _ => true, new EmptyReader());

        var first = await ScanAsync(scanner, @"C:\");
        var second = await ScanAsync(scanner, @"C:\");

        Assert.True(client.Declined);
        foreach (var session in new[] { first, second })
        {
            Assert.Equal(ScanMethod.Standard, session.Method);
            Assert.Equal(FastScanWording.Declined, session.MethodNote);
        }

        Assert.Equal(1, launcher.Starts);
    }

    [Fact]
    public async Task A_network_folder_uses_the_standard_scan_with_a_note()
    {
        var launcher = new FakeLauncher(SmallIndex);
        using var client = new IndexHelperClient(launcher);
        var askedCanFastScan = false;
        var scanner = new FastScanner(client, _ => askedCanFastScan = true, new EmptyReader());

        var session = await ScanAsync(scanner, @"\\server\share\photos");

        Assert.Equal(ScanMethod.Standard, session.Method);
        Assert.Equal(FastScanWording.NetworkFolder, session.MethodNote);
        Assert.Equal(0, launcher.Starts);
        Assert.False(askedCanFastScan);
    }

    [Fact]
    public async Task A_drive_that_cant_be_fast_scanned_uses_the_standard_scan_with_a_note()
    {
        var launcher = new FakeLauncher(SmallIndex);
        using var client = new IndexHelperClient(launcher);
        var scanner = new FastScanner(client, _ => false, new EmptyReader());

        var session = await ScanAsync(scanner, @"C:\");

        Assert.Equal(ScanMethod.Standard, session.Method);
        Assert.Equal(FastScanWording.NotSupported, session.MethodNote);
        Assert.Equal(0, launcher.Starts);
    }

    [Fact]
    public async Task A_folder_scan_reads_its_drives_index()
    {
        var launcher = new FakeLauncher(SmallIndex);
        using var client = new IndexHelperClient(launcher);
        string? checkedVolume = null;
        var scanner = new FastScanner(client, volume => (checkedVolume = volume) is not null, new EmptyReader());

        var session = await ScanAsync(scanner, @"C:\Docs");

        Assert.Equal(ScanMethod.Fast, session.Method);
        Assert.Equal(@"C:\", checkedVolume);
        Assert.Equal(new[] { @"C:\" }, launcher.Asked);
        Assert.Equal("notes.txt", Assert.Single(session.Root.Children).Name);
    }

    [Fact]
    public async Task A_helper_that_never_connects_is_given_up_on()
    {
        var launcher = new FakeLauncher(SmallIndex) { RunsHelper = false };
        using var client = new IndexHelperClient(launcher) { ConnectTimeout = TimeSpan.FromMilliseconds(300) };

        var result = await client.ReadIndexAsync(@"C:\", Ct).WaitAsync(Wait, Ct);

        Assert.Equal(DriveIndexStatus.Failed, result.Status);
        Assert.False(client.Declined);
    }

    [Fact]
    public async Task A_helper_that_never_connects_is_not_started_again_this_run()
    {
        // Otherwise every fast scan would ask for admin again and wait the whole timeout again.
        var launcher = new FakeLauncher(SmallIndex) { RunsHelper = false };
        using var client = new IndexHelperClient(launcher) { ConnectTimeout = TimeSpan.FromMilliseconds(300) };

        var first = await client.ReadIndexAsync(@"C:\", Ct).WaitAsync(Wait, Ct);
        var second = await client.ReadIndexAsync(@"D:\", Ct).WaitAsync(Wait, Ct);

        Assert.Equal((DriveIndexStatus.Failed, DriveIndexStatus.Failed), (first.Status, second.Status));
        Assert.Equal(1, launcher.Starts);
    }

    [Fact]
    public void The_pipe_lets_in_a_helper_run_as_another_admin_account()
    {
        // On a standard account Windows asks for an admin's password, so the helper runs as that admin, not as you.
        // Which process may use the pipe is still decided by the helper's process ID.
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var rules = IndexHelperClient.PipeAccess().GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>();

        var rule = Assert.Single(rules, r => r.IdentityReference.Equals(admins) && r.AccessControlType == AccessControlType.Allow);

        // The same rights, given to this test's account alone, are enough for the helper's kind of connection.
        using var you = WindowsIdentity.GetCurrent();
        var onlyThoseRights = new PipeSecurity();
        onlyThoseRights.AddAccessRule(new PipeAccessRule(you.User!, rule.PipeAccessRights, AccessControlType.Allow));
        var name = "ByteBough-index-" + Guid.NewGuid().ToString("N");
        using var server = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 0, onlyThoseRights);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        client.Connect(TimeSpan.FromSeconds(5));
        Assert.True(client.IsConnected);
    }

    [Fact]
    public async Task A_folder_reached_through_a_link_uses_the_standard_scan_with_a_note()
    {
        // The index describes the drive in the path, but a junction or mount point leads somewhere else.
        var launcher = new FakeLauncher(SmallIndex);
        using var client = new IndexHelperClient(launcher);
        var scanner = new FastScanner(client, _ => true, new EmptyReader(), goesThroughLink: path => path == @"C:\Docs");

        var session = await ScanAsync(scanner, @"C:\Docs");

        Assert.Equal(ScanMethod.Standard, session.Method);
        Assert.Equal(FastScanWording.LinkedFolder, session.MethodNote);
        Assert.Equal(0, launcher.Starts);
    }

    [Fact]
    public async Task A_helper_in_a_folder_you_can_change_is_not_started()
    {
        // A "just me" install: the helper would run as admin from a folder any program running as you can change.
        var launcher = new FakeLauncher(SmallIndex);
        using var client = new IndexHelperClient(launcher);
        var scanner = new FastScanner(client, _ => true, new EmptyReader(), helperIsSafe: () => false);

        var session = await ScanAsync(scanner, @"C:\");

        Assert.Equal(ScanMethod.Standard, session.Method);
        Assert.Equal(FastScanWording.UnsafeInstall, session.MethodNote);
        Assert.Equal(0, launcher.Starts);
    }

    [Fact]
    public void A_junction_and_folders_inside_it_go_through_a_link()
    {
        using var temp = new TempFolder();
        temp.Folder(@"real\sub");
        temp.Junction("link", "real");

        Assert.True(FastScanner.GoesThroughLink(temp.PathOf("link")));
        Assert.True(FastScanner.GoesThroughLink(temp.PathOf(@"link\sub")));
        Assert.False(FastScanner.GoesThroughLink(temp.PathOf(@"real\sub")));
        Assert.False(FastScanner.GoesThroughLink(temp.PathOf("missing")));
        Assert.False(FastScanner.GoesThroughLink(Path.GetPathRoot(temp.Root)!));
    }

    [Fact]
    public async Task Cancelling_while_the_index_is_read_keeps_the_helper_for_the_next_scan()
    {
        using var gate = new ManualResetEventSlim();
        var launcher = new FakeLauncher((root, writer, ct) =>
        {
            gate.Wait(Wait, ct);
            return SmallIndex(root, writer, ct);
        });
        using var client = new IndexHelperClient(launcher);
        using var cancel = new CancellationTokenSource();

        var reading = client.ReadIndexAsync(@"C:\", cancel.Token);
        await WaitUntilAsync(() => !launcher.Asked.IsEmpty);
        cancel.Cancel();

        // The scan stops waiting at once, even though the helper is still busy.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.WaitAsync(Wait, Ct));

        gate.Set();
        var next = await client.ReadIndexAsync(@"C:\", Ct).WaitAsync(Wait, Ct);

        Assert.Equal(DriveIndexStatus.Ok, next.Status);
        Assert.Equal(1, launcher.Starts); // no second admin prompt
    }

    [Fact]
    public void Only_NTFS_drives_can_be_fast_scanned()
    {
        var system = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        Assert.Equal(system.DriveFormat == "NTFS", FastScanner.CanFastScan(system.Name));

        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var missing = Enumerable.Range('D', 23).Select(c => (char)c).First(c => !used.Contains(c));
        Assert.False(FastScanner.CanFastScan($@"{missing}:\"));
    }

    private static DriveIndexStatus SmallIndex(string volumeRoot, DriveIndexWriter writer, CancellationToken ct)
    {
        writer.WriteHeader(DriveIndexStatus.Ok, RootId, message: null);
        writer.Write(Docs);
        writer.Write(Notes);
        writer.Finish();
        return DriveIndexStatus.Ok;
    }

    private static DriveIndexStatus DiesAfterTheHeader(string volumeRoot, DriveIndexWriter writer, CancellationToken ct)
    {
        writer.WriteHeader(DriveIndexStatus.Ok, RootId, message: null);
        writer.Write(Docs);
        throw new InvalidOperationException("The helper stopped part-way.");
    }

    private static async Task<ScanSession> ScanAsync(FastScanner scanner, string root)
    {
        var session = scanner.Start(new ScanRequest(root, ExpectedBytes: null, MaxParallelism: 2), new YoursLabeler(), Ct);
        await session.Completion.WaitAsync(Wait, Ct);
        return session;
    }

    /// <summary>The app's side of the pipe, made by the test, with the helper connected to it.</summary>
    private static async Task<(NamedPipeServerStream Pipe, Task<int> Host)> StartHostAsync(int parentId, IndexSource index)
    {
        var name = "ByteBough-index-" + Guid.NewGuid().ToString("N");
        var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var host = Task.Factory.StartNew(() => IndexHelperHost.Run(name, parentId, index), Ct,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await pipe.WaitForConnectionAsync(Ct).WaitAsync(Wait, Ct);
        return (pipe, host);
    }

    private static Task<DriveIndexReadResult> AskAsync(Stream pipe, string request) =>
        Task.Run(() =>
        {
            pipe.Write(Encoding.UTF8.GetBytes(request + "\n"));
            pipe.Flush();
            return DriveIndexStream.Read(pipe, @"C:\", Ct);
        }, Ct).WaitAsync(Wait, Ct);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(stopwatch.Elapsed < Wait, "Timed out waiting.");
            await Task.Delay(20, Ct);
        }
    }

    /// <summary>Instead of a second ByteBough as admin, runs the helper's side on a thread in this process.</summary>
    private sealed class FakeLauncher(IndexSource index) : IHelperLauncher
    {
        private readonly List<Task<int>> _helpers = [];

        public IndexSource Index { get; set; } = index;

        public HelperStart Answer { get; init; } = HelperStart.Started;

        /// <summary>The process ID to report, when it should differ from the one that really connects.</summary>
        public int? ReportedProcessId { get; init; }

        public bool RunsHelper { get; init; } = true;

        public int Starts { get; private set; }

        public string? Arguments { get; private set; }

        /// <summary>The drives the helpers were asked for, in order.</summary>
        public ConcurrentQueue<string> Asked { get; } = new();

        public Task<int> HostExit => _helpers[^1];

        public HelperStart Start(string arguments, out int processId)
        {
            Starts++;
            Arguments = arguments;
            processId = 0;
            if (Answer != HelperStart.Started)
            {
                return Answer;
            }

            var parts = arguments.Split(' ');
            var parent = int.Parse(parts[2], CultureInfo.InvariantCulture);
            var source = Index;
            if (RunsHelper)
            {
                _helpers.Add(Task.Factory.StartNew(() => IndexHelperHost.Run(parts[1], parent, (root, writer, ct) =>
                {
                    Asked.Enqueue(root);
                    return source(root, writer, ct);
                }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));
            }

            processId = ReportedProcessId ?? Environment.ProcessId;
            return HelperStart.Started;
        }
    }

    private sealed class EmptyReader : IDirectoryReader
    {
        public DirectoryListing Read(string folderPath) => new([], CouldNotRead: false);
    }

    private sealed class YoursLabeler : ILabeler
    {
        private static readonly Label Yours = new(LabelKind.YourFiles, "Your files", "test", Selectable: true);

        public Label LabelFor(ScanNode node) => Yours;
    }
}
