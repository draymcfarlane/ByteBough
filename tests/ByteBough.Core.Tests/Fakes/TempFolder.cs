namespace ByteBough.Core.Tests.Fakes;

/// <summary>
/// A new empty folder under %TEMP%\ByteBough.Tests (the development lock lets clean-up touch only there and
/// the playground), removed again when the test ends.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    private static readonly string BaseFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ByteBough.Tests");

    public TempFolder()
    {
        Path = System.IO.Path.Combine(BaseFolder, "core-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>A path inside this temp folder (not created).</summary>
    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Left behind in the temp folder; the OS cleans it up eventually.
        }
    }
}
