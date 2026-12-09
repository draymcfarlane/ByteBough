using ByteBough.Core.Cleanup;
using ByteBough.Windows.Cleanup;
using static ByteBough.Windows.Tests.Cleanup.TestTree;

namespace ByteBough.Windows.Tests.Cleanup;

public class RecycleBinPrechecksTests
{
    private const long MB = 1_048_576;

    [Fact]
    public async Task Prechecks_flag_a_missing_item()
    {
        using var temp = new TempFolder();
        var gone = temp.File("gone.txt", 10);
        temp.File("here.txt", 10);
        var root = await ScanAsync(temp.Root);
        var plan = Plan(root, "gone.txt", "here.txt");
        File.Delete(gone);

        var checks = new RecycleBinPrechecks(new VolumeInfo()).Check(plan);

        Assert.Equal([PrecheckProblem.Gone, PrecheckProblem.None], checks.Select(c => c.Problem));
        Assert.Equal(plan.Items, checks.Select(c => c.Item));
    }

    [Theory]
    [InlineData(@"\\server\share\backup.vhdx")]
    [InlineData(@"\\server\share")]
    public void Prechecks_flag_a_network_path(string path) =>
        Assert.Equal(PrecheckProblem.NetworkDrive, new RecycleBinPrechecks(new VolumeInfo()).ProblemOf(path, MB));

    [Fact]
    public async Task An_item_partly_gone_is_left_to_the_executor()
    {
        using var temp = new TempFolder();
        var gone = temp.File("gone.txt", 10);
        temp.File("here.txt", 10);
        var root = await ScanAsync(temp.Root);
        var row = new CleanupItem("row", [Find(root, "gone.txt"), Find(root, "here.txt")], 20);
        File.Delete(gone);

        var checks = new RecycleBinPrechecks(new VolumeInfo()).Check(new CleanupPlan([row], CleanupDestination.RecycleBin, null));

        Assert.Equal(PrecheckProblem.None, Assert.Single(checks).Problem);
    }

    [Fact]
    public void Too_big_for_the_Recycle_Bin()
    {
        using var temp = new TempFolder();
        var big = temp.File("big.vhdx", 10);
        var volumes = new FakeVolumes { Limits = new RecycleBinLimits(NukeOnDelete: false, MaxCapacityBytes: 100 * MB) };

        Assert.Equal(PrecheckProblem.TooBigForRecycleBin, new RecycleBinPrechecks(volumes).ProblemOf(big, 101 * MB));
        Assert.Equal(PrecheckProblem.None, new RecycleBinPrechecks(volumes).ProblemOf(big, 100 * MB));
    }

    [Fact]
    public void Recycle_Bin_turned_off_or_a_removable_drive_has_none()
    {
        using var temp = new TempFolder();
        var file = temp.File("a.txt", 10);
        var nuke = new FakeVolumes { Limits = new RecycleBinLimits(NukeOnDelete: true, MaxCapacityBytes: null) };
        var removable = new FakeVolumes { Removable = true };

        Assert.Equal(PrecheckProblem.NoRecycleBinOnDrive, new RecycleBinPrechecks(nuke).ProblemOf(file, MB));
        Assert.Equal(PrecheckProblem.NoRecycleBinOnDrive, new RecycleBinPrechecks(removable).ProblemOf(file, MB));
    }

    [Fact]
    public void No_settings_for_the_drive_skips_the_size_check()
    {
        using var temp = new TempFolder();
        var file = temp.File("a.txt", 10);

        Assert.Equal(PrecheckProblem.None, new RecycleBinPrechecks(new FakeVolumes()).ProblemOf(file, 1024 * 1024 * MB));
    }

    // Task 10: only the path that can't go is flagged; the rest of the row still goes.
    [Fact]
    public async Task A_problem_with_one_path_leaves_the_rest_of_the_row()
    {
        using var temp = new TempFolder();
        temp.File("small.txt", 10);
        temp.File("big.vhdx", 200 * 1024);
        var root = await ScanAsync(temp.Root);
        var small = Find(root, "small.txt");
        var big = Find(root, "big.vhdx");
        var row = new CleanupItem("old stuff", [small, big], small.SizeOnDisk + big.SizeOnDisk);
        var volumes = new FakeVolumes { Limits = new RecycleBinLimits(NukeOnDelete: false, MaxCapacityBytes: 100 * 1024) };

        var checks = new RecycleBinPrechecks(volumes).Check(new CleanupPlan([row], CleanupDestination.RecycleBin, null));

        var check = Assert.Single(checks);
        Assert.Equal((PrecheckProblem.TooBigForRecycleBin, big, big.SizeOnDisk), (check.Problem, check.Node, check.Size));
        Assert.Equal([small], Assert.Single(CleanupPlanner.ToAct([row], checks)).Nodes);
    }

    [Fact]
    public void Volume_info_reads_this_PC()
    {
        var volumes = new VolumeInfo();
        var temp = Path.GetTempPath();

        Assert.Matches("^{[0-9a-fA-F-]{36}}$", volumes.VolumeId(temp));
        Assert.True(volumes.FreeBytes(temp) > 0);
        Assert.False(volumes.IsNetwork(temp));
        Assert.False(volumes.IsRemovable(temp));
        Assert.Null(volumes.VolumeId(@"\\server\share\a.txt"));
    }

    private sealed class FakeVolumes : IVolumeInfo
    {
        public RecycleBinLimits? Limits { get; init; }

        public bool Removable { get; init; }

        public string? VolumeId(string path) => "{00000000-0000-0000-0000-000000000001}";

        public long FreeBytes(string folder) => long.MaxValue;

        public bool IsNetwork(string path) => false;

        public bool IsRemovable(string path) => Removable;

        public RecycleBinLimits? RecycleBin(string volumeId) => Limits;
    }
}
