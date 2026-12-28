using System.Runtime.InteropServices;

namespace MonitorWindows;

internal static class ShellLauncher
{
    public const string WebView2DownloadUrl = "https://developer.microsoft.com/pt-br/microsoft-edge/webview2/#download-section";

    private static readonly HashSet<string> AllowedUrls = new(StringComparer.Ordinal)
    {
        PawnIoProbe.OfficialReleasesUrl,
        WebView2DownloadUrl,
    };

    private static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private const int CsidlDesktop = 0;
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;

    public static bool IsAllowedExternalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;
        return AllowedUrls.Contains(url);
    }

    public static void OpenExternalAllowlistedUrl(IWin32Window? owner, string url)
    {
        if (!IsAllowedExternalUrl(url))
            return;

        if (TryOpenViaDesktopShell(url))
            return;

        // Fail honestly without launching an elevated browser process.
        try
        {
            Clipboard.SetText(url);
        }
        catch
        {
            // Clipboard access may be unavailable; still show the URL text.
        }

        MessageBox.Show(
            owner,
            $"Não foi possível abrir o navegador sem privilégios de administrador.\n\nCopie ou abra manualmente o endereço oficial:\n{url}",
            "Monitor de Hardware",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private static bool TryOpenViaDesktopShell(string url)
    {
        object? shellWindowsObj = null;
        try
        {
            Type? shellWindowsType = Type.GetTypeFromCLSID(ClsidShellWindows);
            if (shellWindowsType is null)
                return false;

            shellWindowsObj = Activator.CreateInstance(shellWindowsType);
            if (shellWindowsObj is null)
                return false;

            dynamic shellWindows = shellWindowsObj;
            object loc = CsidlDesktop;
            object locRoot = 0;
            int hwnd = 0;
            dynamic? desktop = shellWindows.FindWindowSW(ref loc, ref locRoot, SwcDesktop, ref hwnd, SwfoNeedDispatch);
            if (desktop is null)
                return false;

            dynamic shellApp = desktop.Document.Application;
            shellApp.ShellExecute(url, string.Empty, string.Empty, "open", 1);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (shellWindowsObj is not null && Marshal.IsComObject(shellWindowsObj))
                Marshal.ReleaseComObject(shellWindowsObj);
        }
    }
}
