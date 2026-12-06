using System;
using System.Linq;
using System.ServiceProcess;
using System.Windows.Forms;
using MyMinimalist.Blocking;
using MyMinimalist.Setup;
using MyMinimalist.Ui;

namespace MyMinimalist;

/// <summary>
/// One program, several roles:
/// <list type="table">
/// <item><term>(no switch)</term><description>Open the window. Also starts the tray agent if none runs for this user.</description></item>
/// <item><term>--tray</term><description>The tray agent alone. Started at sign-in, and by the service if it isn't running.</description></item>
/// <item><term>--service</term><description>The Windows service that enforces the blocks. Started by Windows.</description></item>
/// <item><term>--install</term><description>Install into Program Files and register the service. Asks for administrator rights.</description></item>
/// <item><term>--uninstall</term><description>Remove everything, if no rules exist. Asks for administrator rights.</description></item>
/// </list>
/// <c>--quiet</c> skips the install/uninstall messages.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool Has(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);

        if (Has("--service"))
        {
            ServiceBase.Run(new GuardService());
            return 0;
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (Has("--install")) return Installer.Install(Has("--quiet"));
        if (Has("--uninstall")) return Installer.Uninstall(Has("--quiet"));
        return Agent.Run(trayOnly: Has("--tray"), handoff: Has("--handoff"));
    }
}
