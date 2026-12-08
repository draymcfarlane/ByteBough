using System.Runtime.InteropServices;
using ByteBough.Windows.Interop;
using Microsoft.Win32.SafeHandles;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// Starts the fast-scan helper: ByteBough again, with the "runas" verb, which makes Windows show its admin
/// permission prompt (User Account Control) and wait for your answer.
/// </summary>
/// <param name="ownerWindow">ByteBough's window, so the prompt comes up in front of it rather than flashing in the taskbar.</param>
public sealed class RunAsLauncher(Func<IntPtr> ownerWindow) : IHelperLauncher
{
    private const int ErrorCancelled = 1223; // you chose No

    public unsafe HelperStart Start(string arguments, out int processId)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        processId = 0;
        if (Environment.ProcessPath is not { } exe)
        {
            return HelperStart.Failed;
        }

        fixed (char* verb = "runas", file = exe, parameters = arguments)
        {
            var info = new NativeMethods.ShellExecuteInfo
            {
                Size = sizeof(NativeMethods.ShellExecuteInfo),
                Mask = NativeMethods.SEE_MASK_NOCLOSEPROCESS | NativeMethods.SEE_MASK_NOASYNC | NativeMethods.SEE_MASK_FLAG_NO_UI,
                Window = ownerWindow(),
                Verb = (IntPtr)verb,
                File = (IntPtr)file,
                Parameters = (IntPtr)parameters,
                Show = NativeMethods.SW_HIDE,
            };

            if (!NativeMethods.ShellExecuteEx(ref info))
            {
                return Marshal.GetLastPInvokeError() == ErrorCancelled ? HelperStart.Declined : HelperStart.Failed;
            }

            using var helper = new SafeProcessHandle(info.Process, ownsHandle: true);
            processId = helper.IsInvalid ? 0 : NativeMethods.GetProcessId(helper);
            return processId != 0 ? HelperStart.Started : HelperStart.Failed;
        }
    }
}
