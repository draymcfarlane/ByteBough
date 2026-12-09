using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Interop;

namespace ByteBough.Windows.Scanning;

/// <summary>What happened when ByteBough asked Windows to start the fast-scan helper as admin.</summary>
public enum HelperStart
{
    Started,
    Declined,
    Failed,
}

/// <summary>Starts the fast-scan helper. The real one (<see cref="RunAsLauncher"/>) runs ByteBough again as admin.</summary>
public interface IHelperLauncher
{
    /// <param name="arguments">The helper's command line, after the program name.</param>
    /// <param name="processId">The helper's process ID, when it started.</param>
    HelperStart Start(string arguments, out int processId);
}

/// <summary>
/// ByteBough's side of fast scan. Reading a drive's index needs admin, so the first fast scan starts a helper
/// (ByteBough again, as admin, after Windows asks you) and asks it for indexes over a named pipe. The helper stays
/// for the rest of the run, so you're asked once. Say no, and fast scan isn't tried again this run.
/// </summary>
public sealed class IndexHelperClient(IHelperLauncher launcher) : IDisposable
{
    private static readonly DriveIndexReadResult NoAdmin = new(DriveIndexStatus.AccessDenied, null, "Fast scan wasn't given admin permission.");

    // One request at a time: the pipe carries one reply after another. Never disposed, because a reply finishing in
    // the background releases it, possibly after Dispose.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    private NamedPipeServerStream? _pipe; // connected to a running helper, or null
    private volatile bool _disposed;
    private bool _neverConnected; // a helper started but didn't connect: it isn't started again this run

    /// <summary>True once you've said no to admin permission. Fast scan isn't asked for again this run.</summary>
    public bool Declined { get; private set; }

    /// <summary>How long a started helper has to connect.</summary>
    internal TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Asks the helper for <paramref name="volumeRoot"/>'s index ("C:\"), starting the helper first if it isn't
    /// running. A helper problem doesn't throw: the result says what went wrong. Cancelling stops waiting at once;
    /// the reply is still read to its end in the background, so the helper stays ready for the next scan.
    /// </summary>
    public async Task<DriveIndexReadResult> ReadIndexAsync(string volumeRoot, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(volumeRoot);
        if (!IndexHelperHost.IsDriveRoot(volumeRoot))
        {
            return Failed(@"Only a whole drive (such as C:\) has a file index to read.");
        }

        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);
        Task<DriveIndexReadResult>? reply = null;
        try
        {
            if (await SendAsync(volumeRoot, ct).ConfigureAwait(false) is { } problem)
            {
                return problem;
            }

            // Not cancellable part-way: a reply cut short would leave the pipe out of step with the helper.
            var pipe = _pipe!;
            reply = Task.Run(() => DriveIndexStream.Read(pipe, volumeRoot, CancellationToken.None), CancellationToken.None);
        }
        finally
        {
            if (reply is null)
            {
                _oneAtATime.Release();
            }
        }

        _ = reply.ContinueWith(FinishReply, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        return await reply.WaitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Closes the pipe, which ends the helper.</summary>
    public void Dispose()
    {
        _disposed = true;
        DropHelper();
    }

    private static DriveIndexReadResult Failed(string message) => new(DriveIndexStatus.Failed, null, message);

    /// <summary>Sends the request to the running helper, or starts one first. Null once sent; otherwise why not.</summary>
    private async Task<DriveIndexReadResult?> SendAsync(string volumeRoot, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Declined)
        {
            return NoAdmin;
        }

        if (_neverConnected)
        {
            return Failed("The fast-scan helper didn't connect earlier, so it isn't started again until ByteBough restarts.");
        }

        if (TrySend(volumeRoot))
        {
            return null; // the helper from an earlier scan
        }

        // No helper yet, or it stopped since the last scan: start one, which means Windows asks for admin.
        DropHelper();
        if (await StartHelperAsync(ct).ConfigureAwait(false) is { } problem)
        {
            return problem;
        }

        return TrySend(volumeRoot) ? null : Failed("The fast-scan helper stopped.");
    }

    private bool TrySend(string volumeRoot)
    {
        if (_pipe is not { IsConnected: true } pipe)
        {
            return false;
        }

        try
        {
            pipe.Write(Encoding.ASCII.GetBytes(IndexHelperHost.Command + volumeRoot + "\n"));
            pipe.Flush();
            return true;
        }
        catch (IOException)
        {
            return false; // the helper has gone
        }
    }

    private async Task<DriveIndexReadResult?> StartHelperAsync(CancellationToken ct)
    {
        var name = IndexHelperHost.PipePrefix + Guid.NewGuid().ToString("N");
        var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            inBufferSize: 0, outBufferSize: 0, PipeAccess());
        try
        {
            var answer = launcher.Start($"{IndexHelperHost.Argument} {name} {Environment.ProcessId}", out var helperId);
            if (answer == HelperStart.Declined)
            {
                Declined = true;
                return NoAdmin;
            }

            if (answer != HelperStart.Started)
            {
                return Failed("Windows couldn't start the fast-scan helper.");
            }

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(ConnectTimeout);
            try
            {
                await pipe.WaitForConnectionAsync(wait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Starting it again would mean asking for admin, and waiting this long, on every scan.
                _neverConnected = true;
                return Failed("The fast-scan helper didn't connect.");
            }

            // Only the helper ByteBough just started may use the pipe. Anything else that got in first is cut off.
            if (!NativeMethods.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientId) || clientId != (uint)helperId)
            {
                return Failed("Something other than ByteBough's helper connected to its pipe.");
            }

            _pipe = pipe;
            pipe = null;
            return null;
        }
        finally
        {
            pipe?.Dispose();
        }
    }

    /// <summary>
    /// Who can open the pipe: your account, and administrators. On a standard account Windows asks for an admin's
    /// password, so the helper runs as that admin rather than as you. Nothing on another PC can open it, and which
    /// process may use it is decided by the helper's process ID once it connects.
    /// </summary>
    internal static PipeSecurity PipeAccess()
    {
        using var you = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(you.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        return security;
    }

    private void FinishReply(Task<DriveIndexReadResult> reply)
    {
        try
        {
            // A failed reply may have been cut short, so the pipe can't be trusted to be in step: let the helper go.
            if (!reply.IsCompletedSuccessfully || reply.Result.Status == DriveIndexStatus.Failed)
            {
                DropHelper();
            }
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <summary>Closes the pipe. The helper sees it close and exits.</summary>
    private void DropHelper() => Interlocked.Exchange(ref _pipe, null)?.Dispose();
}
