namespace ByteBough.Core.Labels;

/// <summary>
/// A label on a scanned item: the chip text Explorer shows, the "why this label" sentence,
/// and whether the item may be ticked for clean-up.
/// </summary>
/// <param name="Rule">The rules.json rule that gave this label, if one did.</param>
/// <param name="Original">For a label Suggestions put on one of your files, the label it replaced.</param>
public sealed record Label(LabelKind Kind, string Chip, string Reason, bool Selectable, string? AppName = null,
    PathRule? Rule = null, Label? Original = null)
{
    /// <summary>
    /// A folder Windows uses (your user folder, Downloads, AppData…). It can't be ticked, and neither can any folder
    /// above it, which the walker marks like a folder holding a System item.
    /// </summary>
    public bool Protected { get; init; }

    /// <summary>Placeholder until the labeler has run on a node.</summary>
    internal static readonly Label Pending = new(LabelKind.Unknown, "", "", Selectable: false);
}
