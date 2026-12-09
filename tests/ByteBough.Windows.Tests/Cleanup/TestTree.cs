using System.Diagnostics;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Scanning;

namespace ByteBough.Windows.Tests.Cleanup;

/// <summary>Scans a temp folder for real and turns some of its items into a clean-up plan.</summary>
internal static class TestTree
{
    public static readonly Label Yours = new(LabelKind.YourFiles, "Your files", "test", Selectable: true);
    public static readonly Label SystemItem = new(LabelKind.System, "System", "test", Selectable: false);

    /// <summary>A name for files the tests send to the Recycle Bin, so they're easy to spot there.</summary>
    public static string TestName() => "bytebough-test-" + Guid.NewGuid().ToString("N")[..8];

    public static async Task<ScanNode> ScanAsync(string root, Func<ScanNode, Label>? labelFor = null)
    {
        var session = new StandardScanner().Start(new ScanRequest(root, ExpectedBytes: null, MaxParallelism: 2),
            new Labeler(labelFor ?? (_ => Yours)), CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return session.Root;
    }

    public static ScanNode Find(ScanNode root, string relativePath)
    {
        var node = root;
        foreach (var name in relativePath.Split('\\'))
        {
            node = node.Children.Single(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    /// <summary>One item per path, to the Recycle Bin.</summary>
    public static CleanupPlan Plan(ScanNode root, params string[] relativePaths) =>
        new(relativePaths.Select(p => Find(root, p)).Select(n => new CleanupItem(n.Name, [n], n.SizeOnDisk)).ToList(),
            CleanupDestination.RecycleBin, null);

    private sealed class Labeler(Func<ScanNode, Label> labelFor) : ILabeler
    {
        public Label LabelFor(ScanNode node) => labelFor(node);
    }
}

/// <summary>
/// A spare drive letter pointing at a temp folder (<c>subst</c>). Windows has no Recycle Bin for it, so a
/// "recycle" there would be a permanent delete: what the executor's guard must refuse. Removed on Dispose.
/// </summary>
internal sealed class SubstDrive : IDisposable
{
    private SubstDrive(string letter) => Letter = letter;

    /// <summary>"X:".</summary>
    public string Letter { get; }

    /// <summary>"X:\".</summary>
    public string Root => Letter + @"\";

    public static SubstDrive Map(string folder)
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var free = "ZYXWVUTSRQPONM".FirstOrDefault(c => !used.Contains(c));
        if (free == default)
        {
            throw new InvalidOperationException("No spare drive letter for subst.");
        }

        var drive = new SubstDrive(free + ":");
        if (Subst($"{drive.Letter} \"{folder}\"") != 0 || !Directory.Exists(drive.Root))
        {
            throw new IOException($"subst {drive.Letter} failed");
        }

        return drive;
    }

    public void Dispose() => Subst($"{Letter} /D");

    private static int Subst(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("subst.exe", arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }
}

/// <summary>Keeps every progress report, in order (the executors report on their own thread).</summary>
internal sealed class ProgressLog : IProgress<CleanupProgress>
{
    private readonly List<CleanupProgress> _reports = [];

    public IReadOnlyList<CleanupProgress> Reports
    {
        get
        {
            lock (_reports)
            {
                return [.. _reports];
            }
        }
    }

    public void Report(CleanupProgress value)
    {
        lock (_reports)
        {
            _reports.Add(value);
        }
    }
}

/// <summary>Runs <paramref name="action"/> when a report matches <paramref name="when"/>.</summary>
internal sealed class OnReport(Func<CleanupProgress, bool> when, Action action) : IProgress<CleanupProgress>
{
    public void Report(CleanupProgress value)
    {
        if (when(value))
        {
            action();
        }
    }
}
