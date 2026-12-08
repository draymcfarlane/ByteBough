using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Scanning;

/// <summary>Writes one drive's index (header, records, end marker) to the writer; <see cref="MftReader.WriteTo"/> in the app.</summary>
internal delegate DriveIndexStatus IndexSource(string volumeRoot, DriveIndexWriter writer, CancellationToken ct);

/// <summary>
/// The fast-scan helper: ByteBough started a second time, as admin, with
/// <c>--index-helper &lt;pipe name&gt; &lt;ByteBough's process ID&gt;</c>. It connects to the pipe ByteBough made and
/// answers each request (one line, "INDEX C:\") with that drive's index, until ByteBough closes the pipe or exits.
/// Only this small part of ByteBough runs as admin. It reads drives and writes nothing anywhere except the pipe.
/// </summary>
public static class IndexHelperHost
{
    public const string Argument = "--index-helper";

    /// <summary>The start of every helper pipe's name; the rest is a new GUID each time.</summary>
    internal const string PipePrefix = "ByteBough-index-";

    /// <summary>Exit code: ByteBough closed the pipe or exited, so the work is done.</summary>
    internal const int Done = 0;

    /// <summary>Exit code: ByteBough was already gone, or its pipe couldn't be opened.</summary>
    internal const int CouldNotStart = 1;

    /// <summary>Exit code: something unexpected stopped the helper (ByteBough sees the reply cut short).</summary>
    internal const int Stopped = 2;

    internal const string Command = "INDEX ";
    private const int MaxRequestChars = 64;
    private const int ConnectTimeoutMs = 30_000;
    private const string Refused = @"The fast-scan helper only reads whole drives, such as C:\.";

    /// <summary>Runs the helper until ByteBough is done with it, and returns the process's exit code.</summary>
    public static int Run(string pipeName, int parentProcessId) => Run(pipeName, parentProcessId, MftReader.WriteTo);

    internal static int Run(string pipeName, int parentProcessId, IndexSource readIndex) =>
        RunAsync(pipeName, parentProcessId, readIndex).GetAwaiter().GetResult(); // no UI thread here, so waiting is safe

    /// <summary>"C:\" style: one letter, a colon and a backslash. The only thing the helper reads.</summary>
    internal static bool IsDriveRoot(string path) =>
        path.Length == 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';

    private static async Task<int> RunAsync(string pipeName, int parentProcessId, IndexSource readIndex)
    {
        using var parent = StillRunning(parentProcessId);
        if (parent is null)
        {
            return CouldNotStart;
        }

        // When ByteBough exits, everything the helper is waiting for is cancelled, so it ends too.
        using var parentGone = new CancellationTokenSource();
        using var stopWatching = new CancellationTokenSource();
        var watcher = CancelWhenExitedAsync(parent, parentGone, stopWatching.Token);
        try
        {
            return await ServeAsync(pipeName, readIndex, parentGone.Token).ConfigureAwait(false);
        }
        finally
        {
            await stopWatching.CancelAsync().ConfigureAwait(false);
            await watcher.ConfigureAwait(false);
        }
    }

    private static Process? StillRunning(int processId)
    {
        Process? process = null;
        try
        {
            process = Process.GetProcessById(processId);
            if (!process.HasExited)
            {
                var running = process;
                process = null;
                return running;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Not running (any more), or not one this helper can watch.
        }
        finally
        {
            process?.Dispose();
        }

        return null;
    }

    private static async Task CancelWhenExitedAsync(Process parent, CancellationTokenSource parentGone, CancellationToken stop)
    {
        try
        {
            await parent.WaitForExitAsync(stop).ConfigureAwait(false);
            await parentGone.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The helper finished first.
        }
    }

    private static async Task<int> ServeAsync(string pipeName, IndexSource readIndex, CancellationToken parentGone)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(ConnectTimeoutMs, parentGone).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return CouldNotStart;
        }

        try
        {
            while (await ReadRequestAsync(pipe, parentGone).ConfigureAwait(false) is { } request)
            {
                var writer = new DriveIndexWriter(pipe);
                var root = request.StartsWith(Command, StringComparison.Ordinal) ? request[Command.Length..] : "";
                if (!IsDriveRoot(root))
                {
                    writer.WriteHeader(DriveIndexStatus.Failed, rootId: 0, Refused);
                    continue;
                }

                // A drive that failed part-way leaves its reply without an end, which ByteBough can only notice by the
                // pipe closing. So after any failure the helper stops, and the next fast scan starts a new one.
                if (readIndex(root, writer, parentGone) == DriveIndexStatus.Failed)
                {
                    return Done;
                }
            }

            return Done; // ByteBough closed the pipe
        }
        catch (OperationCanceledException) when (parentGone.IsCancellationRequested)
        {
            return Done; // ByteBough exited
        }
        catch (IOException)
        {
            return Done; // ByteBough closed the pipe part-way through a reply
        }
#pragma warning disable CA1031 // The helper has no one to report to: it ends, and ByteBough sees the reply cut short.
        catch (Exception)
        {
            return Stopped;
        }
#pragma warning restore CA1031
    }

    /// <summary>The next request line, or null when ByteBough has closed the pipe. Over-long lines are cut (and then refused).</summary>
    private static async Task<string?> ReadRequestAsync(Stream pipe, CancellationToken ct)
    {
        var line = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            if (await pipe.ReadAsync(one, ct).ConfigureAwait(false) == 0)
            {
                return null;
            }

            if (one[0] == (byte)'\n')
            {
                return line.ToString();
            }

            if (line.Length < MaxRequestChars)
            {
                line.Append((char)one[0]);
            }
        }
    }
}
