using Microsoft.Web.WebView2.Core;
using MonitorCore;

namespace MonitorWindows;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();

        using SingleInstanceGuard instance = SingleInstanceGuard.Acquire();
        if (!instance.IsPrimaryInstance)
        {
            instance.SignalExistingInstance();
            return 0;
        }

        if (!IsWebView2RuntimeAvailable())
        {
            DialogResult choice = MessageBox.Show(
                "O Microsoft Edge WebView2 Runtime (Evergreen) não está instalado neste Windows.\n\nDeseja abrir a página oficial da Microsoft para instalar?",
                "Monitor de Hardware",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (choice == DialogResult.Yes)
                ShellLauncher.OpenExternalAllowlistedUrl(null, ShellLauncher.WebView2DownloadUrl);
            return 1;
        }

        PawnIoStatus pawnIoStatus = PawnIoProbe.Inspect();
        using var collector = new LhmCollector();
        using var hub = new TelemetryHub(collector);
        var server = new LoopbackServer(hub);
        try
        {
            hub.Start();
            server.Start();

            using var form = new MainForm(server, pawnIoStatus);
            instance.StartActivationListener(form);
            Application.Run(form);
        }
        finally
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        return 0;
    }

    private static bool IsWebView2RuntimeAvailable()
    {
        try
        {
            string? version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            return !string.IsNullOrWhiteSpace(version);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }
}
