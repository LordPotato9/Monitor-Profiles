using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using MonitorTool.Core.Core;
using MonitorTool.Core.Models;

namespace MonitorTool;

/// <summary>
/// Lets the windowless executable write to the console of whoever started it.
/// </summary>
/// <remarks>
/// A WinExe has no console of its own, so the handle of the console that started
/// the process is opened by name (CONOUT$) instead of relying on the standard
/// handles, which are not set up for a graphical process.
/// </remarks>
internal static class ConsoleOutput
{
    private const int AttachParentProcess = -1;
    private const int StdOutputHandle = -11;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FileAttributeNormal = 0x00000080;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    /// <summary>
    /// Prints the displays the tool can see. Used by the "--dump" switch so the
    /// behaviour of a copied executable can be checked on an unknown machine.
    /// </summary>
    public static void DumpDisplays()
    {
        var text = new StringBuilder();

        try
        {
            var service = new DisplayService();
            DisplaySnapshot snapshot = service.Capture();

            text.AppendLine("Monitor Tool " + typeof(ConsoleOutput).Assembly.GetName().Version);
            text.AppendLine($"active={snapshot.ActiveCount} connected={snapshot.PresentCount} remembered={snapshot.RememberedCount}");
            text.AppendLine();

            foreach (MonitorInfo monitor in snapshot.Monitors)
            {
                string note = monitor.HasConnectedTwin ? "   [also known on another output]" : string.Empty;

                text.AppendLine($"  {monitor.Name,-20} {monitor.StateText,-14} {monitor.Port ?? "-",-16} {monitor.DetailText}{note}");
            }

            text.AppendLine();
            text.AppendLine("Layout folder: " + new ProfileStore().Directory);
        }
        catch (Exception ex)
        {
            text.AppendLine("dump failed: " + ex.Message);
        }

        Write(text.ToString());
    }

    /// <summary>Prints the usage text.</summary>
    public static void PrintHelp()
    {
        var text = new StringBuilder();
        text.AppendLine("Monitor Tool");
        text.AppendLine();
        text.AppendLine("  MonitorTool.exe            open the window");
        text.AppendLine("  MonitorTool.exe --dump     print the detected displays and exit");
        text.AppendLine("  MonitorTool.exe --help     show this text");

        Write(text.ToString());
    }

    private static void Write(string text)
    {
        try
        {
            // The inherited standard output is the best target: it is the console of
            // whoever started the tool, or the file the output was redirected into.
            IntPtr inherited = GetStdHandle(StdOutputHandle);
            if (inherited != IntPtr.Zero && inherited != InvalidHandleValue)
            {
                using var inheritedStream = new FileStream(new SafeFileHandle(inherited, ownsHandle: false), FileAccess.Write);
                using var inheritedWriter = new StreamWriter(inheritedStream) { AutoFlush = true };
                inheritedWriter.Write(text);
                return;
            }

            // No standard output, so fall back to the console of the parent process.
            AttachConsole(AttachParentProcess);

            using SafeFileHandle handle = CreateFile(
                "CONOUT$",
                GenericWrite,
                FileShareRead | FileShareWrite,
                IntPtr.Zero,
                OpenExisting,
                FileAttributeNormal,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                // No console to write to, the text is simply lost.
                return;
            }

            using var stream = new FileStream(handle, FileAccess.Write);
            using var writer = new StreamWriter(stream) { AutoFlush = true };
            writer.Write(text);
        }
        catch (Exception)
        {
            // The diagnostic output is a nicety, it must never take the tool down.
        }
    }
}
