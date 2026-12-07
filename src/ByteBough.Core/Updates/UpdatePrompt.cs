namespace ByteBough.Core.Updates;

public static class UpdatePrompt
{
    /// <summary>
    /// Whether a found update opens the "A new version is ready" dialog. A check you asked for always does.
    /// An automatic one doesn't reopen it for a version you said "Later" to, only for an even newer one.
    /// </summary>
    public static bool ShouldOpenDialog(AppVersion offered, AppVersion? putOff, bool manual) =>
        manual || putOff is not { } later || offered > later;
}
