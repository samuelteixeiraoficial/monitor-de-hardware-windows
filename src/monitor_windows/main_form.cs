using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using MonitorCore;

namespace MonitorWindows;

internal sealed class MainForm : Form
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly LoopbackServer _server;
    private readonly WebView2 _webView;
    private readonly Panel _noticeStrip;
    private bool _darkMode;

    public MainForm(LoopbackServer server, PawnIoStatus pawnIoStatus)
    {
        _server = server;
        _darkMode = DetectSystemDarkMode();

        Text = "Monitor de Hardware";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(920, 620);
        Size = new Size(1240, 820);
        BackColor = _darkMode ? Color.FromArgb(14, 16, 20) : Color.FromArgb(243, 244, 247);

        _noticeStrip = BuildNoticeStrip(pawnIoStatus, _darkMode);
        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = BackColor,
        };

        Controls.Add(_webView);
        Controls.Add(_noticeStrip);

        Shown += async (_, _) => await InitializeWebViewAsync();
        HandleCreated += (_, _) => ApplyTitlebarTheme();
    }

    private void ApplyTitlebarTheme()
    {
        try
        {
            int useDark = _darkMode ? 1 : 0;
            DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
        }
        catch
        {
            // Older Windows builds ignore DWM dark titlebar attribute.
        }
    }

    private static bool DetectSystemDarkMode()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? val = key?.GetValue("AppsUseLightTheme");
            return val is int i ? i == 0 : true;
        }
        catch
        {
            return true;
        }
    }

    private Panel BuildNoticeStrip(PawnIoStatus status, bool dark)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Visible = status.State != PawnIoState.Ready,
            BackColor = dark ? Color.FromArgb(28, 34, 46) : Color.FromArgb(232, 239, 250),
            Padding = new Padding(12, 0, 8, 0),
        };

        if (status.State == PawnIoState.Ready)
            return panel;

        Color fg = dark ? Color.FromArgb(219, 228, 242) : Color.FromArgb(30, 41, 59);
        Color linkColor = dark ? Color.FromArgb(147, 197, 253) : Color.FromArgb(29, 78, 216);

        string message = status.State == PawnIoState.NotInstalled
            ? "Leituras completas de CPU e módulos de memória RAM exigem o driver opcional PawnIO (não embutido)."
            : $"O PawnIO ({status.InstalledVersion}) parece instalado, mas não pôde ser aberto (reinicie ou verifique a Integridade de Memória).";

        var closeBtn = new Button
        {
            Text = "×",
            Dock = DockStyle.Right,
            Width = 30,
            FlatStyle = FlatStyle.Flat,
            ForeColor = fg,
            BackColor = panel.BackColor,
            Cursor = Cursors.Hand,
            TabStop = true,
        };
        closeBtn.FlatAppearance.BorderSize = 0;
        closeBtn.Click += (_, _) => panel.Visible = false;

        var link = new LinkLabel
        {
            Text = "Baixar PawnIO oficial",
            AutoSize = true,
            Dock = DockStyle.Right,
            TextAlign = ContentAlignment.MiddleRight,
            LinkColor = linkColor,
            ActiveLinkColor = linkColor,
            VisitedLinkColor = linkColor,
            Padding = new Padding(8, 10, 10, 0),
        };
        link.LinkClicked += (_, _) => ShellLauncher.OpenExternalAllowlistedUrl(this, PawnIoProbe.OfficialReleasesUrl);

        var label = new Label
        {
            Text = message,
            Dock = DockStyle.Fill,
            ForeColor = fg,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };

        panel.Controls.Add(label);
        panel.Controls.Add(link);
        panel.Controls.Add(closeBtn);
        return panel;
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            string userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MonitorDeHardware",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            CoreWebView2 core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;

            core.NavigationStarting += (_, e) =>
            {
                if (IsAllowedLoopbackUri(e.Uri))
                    return;
                e.Cancel = true;
                if (ShellLauncher.IsAllowedExternalUrl(e.Uri))
                    ShellLauncher.OpenExternalAllowlistedUrl(this, e.Uri);
            };

            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (ShellLauncher.IsAllowedExternalUrl(e.Uri))
                    ShellLauncher.OpenExternalAllowlistedUrl(this, e.Uri);
            };

            core.Navigate(_server.BaseUrl);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"Não foi possível iniciar o WebView2 Runtime:\n{ex.Message}",
                "Monitor de Hardware",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            Close();
        }
    }

    private bool IsAllowedLoopbackUri(string? uriText)
    {
        if (!Uri.TryCreate(uriText, UriKind.Absolute, out Uri? uri))
            return false;
        return uri.Scheme == Uri.UriSchemeHttp
            && uri.Host == "127.0.0.1"
            && uri.Port == _server.Port;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _webView.Dispose();
        base.Dispose(disposing);
    }
}
