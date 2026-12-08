namespace ByteBough.Core.Labels;

/// <summary>
/// One entry in rules.json. <see cref="Pattern"/> is a path that may start with a token such as
/// {LocalAppData}; a * matches within one folder name.
/// </summary>
/// <param name="Name">What Suggestions calls it ("npm cache"). Cache and Temp rules always have one.</param>
/// <param name="Note">A tip Suggestions shows instead of the path ("Close Chrome first..."), if there is one.</param>
public sealed record PathRule(string Id, LabelKind Kind, string Pattern, string Chip, string Reason,
    string? Name = null, string? Note = null);
