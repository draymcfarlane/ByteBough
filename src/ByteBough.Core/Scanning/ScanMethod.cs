namespace ByteBough.Core.Scanning;

/// <summary>How a scan reads the drive: folder by folder (Standard), or from the drive's file index (Fast).</summary>
public enum ScanMethod
{
    Standard,
    Fast,
}

/// <summary>The reader a scan walks with, how it reads, and a note for the Scanning screen (why it isn't fast, say).</summary>
public sealed record ReaderChoice(IDirectoryReader Reader, ScanMethod Method, string? Note);
