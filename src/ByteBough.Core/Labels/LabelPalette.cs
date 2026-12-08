namespace ByteBough.Core.Labels;

/// <summary>A label chip's background and text colours, each 0xRRGGBB.</summary>
public readonly record struct ChipColors(uint Back, uint Fore);

/// <summary>
/// The colours of a label chip in the dark and light themes. The dark ones are the designs'
/// (3-explorer.html, 4-suggestions.html); the light ones are the same hues as a pale chip with deep text.
/// Every pair reads at 4.5:1 or better (LabelPaletteTests checks).
/// </summary>
public static class LabelPalette
{
    // Red: part of Windows, or a folder that isn't scanned. Never selectable.
    private static readonly ChipColors RedDark = new(0x3A2224, 0xF4A3A6);
    private static readonly ChipColors RedLight = new(0xFCE4E4, 0xA1262D);

    // Teal: caches and temp files, safe to clear.
    private static readonly ChipColors TealDark = new(0x1D3533, 0x6EE0D3);
    private static readonly ChipColors TealLight = new(0xD5F2EE, 0x0E6B61);

    // Blue: installed apps, app files, duplicates.
    private static readonly ChipColors BlueDark = new(0x1F2A40, 0x9CBBFF);
    private static readonly ChipColors BlueLight = new(0xE1EAFE, 0x2A55B5);

    // Purple: likely older versions.
    private static readonly ChipColors PurpleDark = new(0x2E2540, 0xCDB0FF);
    private static readonly ChipColors PurpleLight = new(0xECE3FD, 0x6A3BC2);

    // Amber: old downloads.
    private static readonly ChipColors AmberDark = new(0x3A3020, 0xF5C77A);
    private static readonly ChipColors AmberLight = new(0xFBEFD5, 0x8A5300);

    // Grey: everything else (your files, unknown, drives, other accounts).
    private static readonly ChipColors PlainDark = new(0x262A30, 0xC9CDD3);
    private static readonly ChipColors PlainLight = new(0xECEEF1, 0x3D434B);

    public static ChipColors For(LabelKind kind, bool dark) => kind switch
    {
        LabelKind.System or LabelKind.NotScanned => dark ? RedDark : RedLight,
        LabelKind.Cache or LabelKind.Temp => dark ? TealDark : TealLight,
        LabelKind.InstalledApps or LabelKind.AppOwned or LabelKind.Duplicate => dark ? BlueDark : BlueLight,
        LabelKind.LikelyVersion => dark ? PurpleDark : PurpleLight,
        LabelKind.OldDownload => dark ? AmberDark : AmberLight,
        _ => dark ? PlainDark : PlainLight,
    };
}
