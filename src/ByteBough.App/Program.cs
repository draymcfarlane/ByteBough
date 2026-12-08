using System.Globalization;
using ByteBough.Windows.Scanning;

namespace ByteBough.App;

/// <summary>
/// ByteBough's entry point (replacing the one WinUI generates). Normally it starts the app. Started as the fast-scan
/// helper (<c>ByteBough.exe --index-helper &lt;pipe&gt; &lt;process ID&gt;</c>, always as admin), it reads drive
/// indexes for the ByteBough that started it, shows no window, and exits when that ByteBough is done with it.
/// </summary>
public static class Program
{
    private const int BadArguments = 1;

    [STAThread]
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length > 0 && args[0] == IndexHelperHost.Argument)
        {
            return args is [_, var pipe, var parent] && int.TryParse(parent, NumberStyles.None, CultureInfo.InvariantCulture, out var parentId)
                ? IndexHelperHost.Run(pipe, parentId)
                : BadArguments; // never start the whole app as admin
        }

        XamlGeneratedProgram.XamlGeneratedMain();
        return 0;
    }
}
