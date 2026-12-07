namespace ByteBough.Core.Updates;

/// <summary>Reads a .sha256 file: the hash, optionally followed by the file name (what sha256sum writes).</summary>
public static class Sha256File
{
    /// <summary>The hash in lower case, or null if the text doesn't start with 64 hex digits.</summary>
    public static string? ParseHash(string text)
    {
        var first = text.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return first is { Length: 64 } && first.All(char.IsAsciiHexDigit) ? first.ToLowerInvariant() : null;
    }
}
