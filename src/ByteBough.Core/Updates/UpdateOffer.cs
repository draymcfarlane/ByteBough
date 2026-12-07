namespace ByteBough.Core.Updates;

/// <summary>A newer release that can be installed: where its installer and hash file are, and what changed.</summary>
/// <param name="Notes">Every version between the installed one and this one, newest first.</param>
public sealed record UpdateOffer(
    AppVersion Version,
    Uri InstallerUrl,
    Uri HashUrl,
    Uri ReleasePage,
    long InstallerSize,
    IReadOnlyList<ReleaseNote> Notes);

/// <summary>One release's notes, already turned into plain text.</summary>
public sealed record ReleaseNote(AppVersion Version, string Text);

public enum UpdateCheckOutcome
{
    UpToDate,
    Available,
    DevelopmentBuild,
    Failed,
}

/// <summary>What a check found. <see cref="Offer"/> is set when an update is available, <see cref="Message"/> when the check failed.</summary>
public sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, UpdateOffer? Offer = null, string? Message = null);
