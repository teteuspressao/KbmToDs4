using System.Diagnostics;
using KbmToDs4.Config;
using KbmToDs4.Engine;
using KbmToDs4.Gui;

namespace KbmToDs4;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "KbmToDs4.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("KBM → DS4 is already running.", "KBM → DS4", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Garante que o cursor nunca fica preso/oculto se o processo cair.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => CursorLock.ForceRestore();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => CursorLock.ForceRestore();
        Application.ThreadException += (_, e) =>
        {
            CursorLock.ForceRestore();
            MessageBox.Show(e.Exception.ToString(), "Unexpected error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        try
        {
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal;
        }
        catch
        {
            // sem permissão: segue em Normal
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // Drivers: ViGEmBus is required; HidHide is only offered on the first run (or with --setup).
        bool firstRun = !File.Exists(new ConfigManager().LastProfilePath);
        if (args.Contains("--setup")
            || !DriverSetup.IsViGEmBusReady()
            || (firstRun && !DriverSetup.IsHidHideInstalled()))
        {
            using var setup = new SetupForm();
            if (setup.ShowDialog() != DialogResult.OK) return;
        }

        Application.Run(new MainForm());
    }
}
