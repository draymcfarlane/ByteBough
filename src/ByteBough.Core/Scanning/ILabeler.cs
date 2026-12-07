using ByteBough.Core.Labels;

namespace ByteBough.Core.Scanning;

/// <summary>
/// Decides each item's label as it is found. Called once per node, and always after the
/// node's parent has been labeled, so a labeler can build on the parent's label.
/// </summary>
public interface ILabeler
{
    Label LabelFor(ScanNode node);
}
