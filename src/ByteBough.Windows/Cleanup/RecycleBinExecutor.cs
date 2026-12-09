using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Explorer;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Interop;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// Sends a confirmed plan to the Recycle Bin with the Windows shell's IFileOperation, the same engine File
/// Explorer uses. One of the only two classes that touch user files. It never deletes permanently: each item is
/// re-checked just before it goes, and the sink's guard refuses anything Windows wouldn't recycle.
/// </summary>
public sealed class RecycleBinExecutor(CleanupLock cleanupLock, CleanupLog log) : ICleanupExecutor
{
    // FOFX_RECYCLEONDELETE | FOF_ALLOWUNDO: recycle. FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI: no Windows
    // dialogs, ByteBough reports every outcome itself. FOF_WANTNUKEWARNING: tell us when it would delete permanently
    // (it shows no dialog with the others set; the sink refuses those).
    internal const uint Flags = 0x0008_0000 | 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000;

    // Win32 errors as HRESULTs, and the shell copy engine's own codes (sherrors.h) that wrap them.
    private const int E_ACCESSDENIED = unchecked((int)0x80070005);
    private const int ERROR_FILE_NOT_FOUND = unchecked((int)0x80070002);
    private const int ERROR_PATH_NOT_FOUND = unchecked((int)0x80070003);
    private const int ERROR_SHARING_VIOLATION = unchecked((int)0x80070020);
    private const int ERROR_LOCK_VIOLATION = unchecked((int)0x80070021);
    private const int COPYENGINE_E_REQUIRES_ELEVATION = unchecked((int)0x80270002);
    private const int COPYENGINE_E_ACCESS_DENIED_SRC = unchecked((int)0x80270021);
    private const int COPYENGINE_E_PATH_NOT_FOUND_SRC = unchecked((int)0x80270023);
    private const int COPYENGINE_E_SHARING_VIOLATION_SRC = unchecked((int)0x80270027);
    private const int COPYENGINE_E_RECYCLE_FORCE_NUKE = unchecked((int)0x80270036);
    private const int COPYENGINE_E_RECYCLE_SIZE_TOO_BIG = unchecked((int)0x80270037);
    private const int COPYENGINE_E_RECYCLE_BIN_NOT_FOUND = unchecked((int)0x8027003A);

    public Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, IProgress<CleanupProgress> progress, CancellationToken ct)
    {
        if (plan.Destination != CleanupDestination.RecycleBin)
        {
            throw new ArgumentException("This plan isn't for the Recycle Bin.", nameof(plan));
        }

        // IFileOperation needs a single-threaded apartment (STA) thread. A thread of its own keeps the window free.
        var finished = new TaskCompletionSource<IReadOnlyList<ItemOutcome>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                finished.SetResult(Run(plan, progress, ct));
            }
            catch (Exception e)
            {
                finished.SetException(e);
            }
        })
        {
            IsBackground = true,
            Name = "ByteBough Recycle Bin",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return finished.Task;
    }

    private List<ItemOutcome> Run(CleanupPlan plan, IProgress<CleanupProgress> progress, CancellationToken ct)
    {
        var work = plan.Items.SelectMany((item, row) => item.Nodes.Select(node => (Item: item, Row: row, Node: node))).ToList();
        var rows = plan.Items.Count;
        var outcomes = new List<ItemOutcome>(work.Count);
        var batch = plan.Batch;

        // Safety rule 5: no clean-up without its log. If the log can't be written, nothing is touched.
        string? stopped = null;
        try
        {
            log.CheckWritable();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stopped = "The clean-up log couldn't be written, so nothing was touched.";
        }

        for (var i = 0; i < work.Count; i++)
        {
            var (item, row, node) = work[i];

            // The words count rows, as Step 2 does ("Move 5 items", then "Moving 1 of 5"); the bar counts paths.
            progress.Report(new CleanupProgress(row, rows, item.Title) { Fraction = (double)i / work.Count });

            ItemOutcome outcome;
            try
            {
                outcome = stopped is not null || ct.IsCancellationRequested
                    ? new ItemOutcome(item, node.FullPath, OutcomeKind.Cancelled, node.SizeOnDisk, Detail: stopped)
                    : RecycleOne(item, node);
            }
            catch (Exception e)
            {
                // Something unexpected fails only this path; the rest still go.
                outcome = new ItemOutcome(item, node.FullPath, OutcomeKind.Failed, node.SizeOnDisk, Detail: e.Message);
            }

            outcomes.Add(outcome);

            if (stopped is null)
            {
                try
                {
                    log.Append(CleanupLogEntry.For(outcome, batch, CleanupDestination.RecycleBin, null, DateTime.UtcNow));
                }
                catch (Exception)
                {
                    stopped = "The clean-up log couldn't be written, so ByteBough stopped.";
                }
            }
        }

        progress.Report(new CleanupProgress(rows, rows, "") { Fraction = 1 });
        return outcomes;
    }

    private ItemOutcome RecycleOne(CleanupItem item, ScanNode node)
    {
        var path = node.FullPath;
        ItemOutcome Outcome(OutcomeKind kind, string? detail = null) => new(item, path, kind, node.SizeOnDisk, Detail: detail);

        // Checked again just before acting: it can still be ticked, the development lock allows it, it still exists, and
        // for a duplicate, the copy being kept is as it was.
        if (!Selection.CanSelect(node))
        {
            return Outcome(OutcomeKind.Failed, "It can't be ticked any more, so it was left alone.");
        }

        if (!cleanupLock.Allows(path))
        {
            return Outcome(OutcomeKind.Blocked);
        }

        if (!Exists(path))
        {
            return Outcome(OutcomeKind.NotFound);
        }

        if (item.Keep is { } keep && KeptCopy.Changed(keep))
        {
            return Outcome(OutcomeKind.SkippedKeptCopyChanged);
        }

        var hr = NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, FileOperationIds.ShellItem, out var shellItem);
        if (hr < 0 || shellItem is null)
        {
            return FromResult(hr);
        }

        IFileOperation? operation = null;
        try
        {
            hr = NativeMethods.CoCreateInstance(FileOperationIds.FileOperationClass, IntPtr.Zero, NativeMethods.CLSCTX_ALL,
                FileOperationIds.FileOperation, out operation);
            if (hr < 0 || operation is null)
            {
                return Outcome(OutcomeKind.Failed, Describe(hr));
            }

            var sink = new FileOperationSink();
            operation.SetOperationFlags(Flags);
            operation.Advise(sink, out var cookie);
            operation.DeleteItem(shellItem, null);
            var performed = operation.PerformOperations();
            operation.Unadvise(cookie);

            if (sink.RefusedPermanentDelete)
            {
                return Outcome(OutcomeKind.SkippedNoRecycleBin, "Windows would have deleted it permanently, so it was left alone.");
            }

            var result = sink.DeleteResult ?? performed;
            if (result >= 0)
            {
                return Exists(path) ? Outcome(OutcomeKind.Failed, "Windows said it was recycled, but it's still there.") : Outcome(OutcomeKind.Recycled);
            }

            return FromResult(result);
        }
        finally
        {
            // Let go of the COM objects here, on the thread that made them.
            ((object?)operation as ComObject)?.FinalRelease();
            ((object)shellItem as ComObject)?.FinalRelease();
        }

        ItemOutcome FromResult(int code) => code switch
        {
            E_ACCESSDENIED or COPYENGINE_E_ACCESS_DENIED_SRC or COPYENGINE_E_REQUIRES_ELEVATION => Outcome(OutcomeKind.SkippedNeedsAdmin),
            ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION or COPYENGINE_E_SHARING_VIOLATION_SRC => Outcome(OutcomeKind.InUse),
            ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND or COPYENGINE_E_PATH_NOT_FOUND_SRC => Outcome(OutcomeKind.NotFound),
            COPYENGINE_E_RECYCLE_SIZE_TOO_BIG => Outcome(OutcomeKind.SkippedTooBig),
            COPYENGINE_E_RECYCLE_FORCE_NUKE or COPYENGINE_E_RECYCLE_BIN_NOT_FOUND => Outcome(OutcomeKind.SkippedNoRecycleBin),
            _ => Outcome(OutcomeKind.Failed, Describe(code)),
        };
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string Describe(int hr)
    {
        var code = $"0x{hr:X8}";
        var message = Marshal.GetExceptionForHR(hr)?.Message;
        return message is null || message.Contains(code, StringComparison.OrdinalIgnoreCase)
            ? $"Windows error {code}"
            : $"{message} ({code})";
    }
}
