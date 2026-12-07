namespace ByteBough.Core.Labels;

/// <summary>
/// A label on a scanned item: the chip text Explorer shows, the "why this label" sentence,
/// and whether the item may be ticked for clean-up.
/// </summary>
public sealed record Label(LabelKind Kind, string Chip, string Reason, bool Selectable, string? AppName = null)
{
    /// <summary>Placeholder until the labeler has run on a node.</summary>
    internal static readonly Label Pending = new(LabelKind.Unknown, "", "", Selectable: false);
}
