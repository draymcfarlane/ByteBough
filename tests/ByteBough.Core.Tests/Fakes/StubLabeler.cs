using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Fakes;

/// <summary>Labels the given paths (and everything under them) System, and everything else Your files.</summary>
public sealed class StubLabeler(params string[] systemPaths) : ILabeler
{
    public static readonly Label Yours = new(LabelKind.YourFiles, "Your files", "test", Selectable: true);
    public static readonly Label Sys = new(LabelKind.System, "System", "test", Selectable: false);

    public Label LabelFor(ScanNode node) =>
        systemPaths.Any(p => WinPath.IsSameOrUnder(node.FullPath, p)) ? Sys : Yours;
}
