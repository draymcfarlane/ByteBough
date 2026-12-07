namespace ByteBough.Core.Scanning;

/// <summary>The contents of one folder, or <see cref="CouldNotRead"/> when access was denied or it vanished.</summary>
public sealed record DirectoryListing(IReadOnlyList<DirectoryEntry> Entries, bool CouldNotRead);
