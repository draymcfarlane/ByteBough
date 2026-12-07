namespace ByteBough.Core.Labels;

/// <summary>
/// One entry in rules.json. <see cref="Pattern"/> is a path that may start with a token such as
/// {LocalAppData}; a * matches within one folder name.
/// </summary>
public sealed record PathRule(string Id, LabelKind Kind, string Pattern, string Chip, string Reason);
