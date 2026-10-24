using MonitorTool.UI;

namespace MonitorTool;

/// <summary>The entry point of the tool.</summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        foreach (string argument in args)
        {
            switch (argument.ToLowerInvariant())
            {
                case "--dump":
                case "-dump":
                case "/dump":
                    ConsoleOutput.DumpDisplays();
                    return;

                case "--help":
                case "-h":
                case "-?":
                case "/?":
                    ConsoleOutput.PrintHelp();
                    return;
            }
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
