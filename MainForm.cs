using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Aeroflow.Hardware;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Aeroflow;

public sealed class MainForm : Form
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;
    private const int DWMWA_BORDER_COLOR = 34;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly WebView2 _webView = new();
    private readonly FanService _fanService = new();
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private bool _webReady;
    private TelemetrySnapshot? _pendingSnapshot;

    public MainForm()
    {
        Text = "AEROFLOW";
        ClientSize = new Size(1120, 700);
        MinimumSize = new Size(940, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(10, 12, 16);
        ForeColor = Color.FromArgb(239, 243, 247);
        DoubleBuffered = true;

        TryLoadEmbeddedIcon();
        ApplyDarkWindowFrame();

        _webView.Dock = DockStyle.Fill;
        _webView.DefaultBackgroundColor = Color.FromArgb(10, 12, 16);
        Controls.Add(_webView);

        Load += OnFormLoadAsync;
        FormClosing += OnFormClosing;
        _fanService.TelemetryUpdated += OnTelemetryUpdated;
    }

    private void TryLoadEmbeddedIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("aeroflow.ico", StringComparison.OrdinalIgnoreCase));
            if (resName != null)
            {
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream != null)
                    Icon = new Icon(stream);
            }
            else
            {
                var diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", "aeroflow.ico");
                if (File.Exists(diskPath))
                    Icon = new Icon(diskPath);
            }
        }
        catch
        {
            // Keep default window icon if embedded resource unavailable
        }
    }

    private static string? ResolveOrExtractWwwRoot()
    {
        string localWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (File.Exists(Path.Combine(localWwwRoot, "index.html")))
            return localWwwRoot;

        var asm = Assembly.GetExecutingAssembly();
        const string prefix = "wwwroot/";
        var resourceNames = asm.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (resourceNames.Length == 0)
            return null;

        string targetDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AEROFLOW",
            "wwwroot"
        );
        Directory.CreateDirectory(targetDir);

        string versionStamp = asm.ManifestModule.ModuleVersionId.ToString("N");
        string stampFile = Path.Combine(targetDir, ".version");

        bool needsExtract = !File.Exists(stampFile)
            || !string.Equals(File.ReadAllText(stampFile).Trim(), versionStamp, StringComparison.Ordinal);

        if (!needsExtract)
        {
            foreach (string resName in resourceNames)
            {
                string relativePath = resName[prefix.Length..].Replace('/', Path.DirectorySeparatorChar);
                if (!File.Exists(Path.Combine(targetDir, relativePath)))
                {
                    needsExtract = true;
                    break;
                }
            }
        }

        if (needsExtract)
        {
            string fullTargetRoot = Path.GetFullPath(targetDir) + Path.DirectorySeparatorChar;
            foreach (string resName in resourceNames)
            {
                string relativePath = resName[prefix.Length..].Replace('/', Path.DirectorySeparatorChar);
                string destPath = Path.GetFullPath(Path.Combine(targetDir, relativePath));
                if (!destPath.StartsWith(fullTargetRoot, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? destDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destDir))
                    Directory.CreateDirectory(destDir);

                using var src = asm.GetManifestResourceStream(resName);
                if (src == null) continue;
                using var dst = File.Create(destPath);
                src.CopyTo(dst);
            }

            File.WriteAllText(stampFile, versionStamp);
        }

        return File.Exists(Path.Combine(targetDir, "index.html")) ? targetDir : null;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDarkWindowFrame();
    }

    private void ApplyDarkWindowFrame()
    {
        if (!IsHandleCreated) return;
        try
        {
            int useDark = 1;
            DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));

            // COLORREF is 0x00BBGGRR -> #0A0C10 = R:0x0A, G:0x0C, B:0x10
            int captionColor = 0x00100C0A;
            DwmSetWindowAttribute(Handle, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));

            int borderColor = 0x00221C18;
            DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));

            int textColor = 0x00E8E2DC;
            DwmSetWindowAttribute(Handle, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
        }
        catch
        {
            // Older Windows builds ignore newer DWM attributes gracefully
        }
    }

    private async void OnFormLoadAsync(object? sender, EventArgs e)
    {
        try
        {
            string userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AEROFLOW",
                "WebView2"
            );
            Directory.CreateDirectory(userDataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await _webView.EnsureCoreWebView2Async(env);

            var core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;

            string? wwwroot = ResolveOrExtractWwwRoot();
            if (string.IsNullOrEmpty(wwwroot) || !Directory.Exists(wwwroot))
            {
                MessageBox.Show(
                    "Не удалось подготовить файлы интерфейса AEROFLOW.",
                    "AEROFLOW",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
                Close();
                return;
            }

            core.SetVirtualHostNameToFolderMapping(
                "aeroflow.local",
                wwwroot,
                CoreWebView2HostResourceAccessKind.Allow
            );

            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationCompleted += (_, _) =>
            {
                _webReady = true;
                if (_pendingSnapshot != null)
                    PostTelemetry(_pendingSnapshot);
            };

            core.Navigate("https://aeroflow.local/index.html");
            _fanService.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Не удалось инициализировать WebView2 Runtime.\n{ex.Message}",
                "AEROFLOW",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error
            );
            Close();
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var raw = e.TryGetWebMessageAsString();
            if (string.IsNullOrWhiteSpace(raw)) return;
            var cmd = JsonSerializer.Deserialize<ClientCommand>(raw, _jsonOptions);
            if (cmd != null)
                _fanService.HandleCommand(cmd);
        }
        catch
        {
            // Ignore malformed client message
        }
    }

    private void OnTelemetryUpdated(TelemetrySnapshot snapshot)
    {
        if (IsDisposed) return;

        if (!_webReady)
        {
            _pendingSnapshot = snapshot;
            return;
        }

        if (InvokeRequired)
        {
            try { BeginInvoke(() => PostTelemetry(snapshot)); } catch { }
            return;
        }

        PostTelemetry(snapshot);
    }

    private void PostTelemetry(TelemetrySnapshot snapshot)
    {
        if (!_webReady || _webView.CoreWebView2 == null || IsDisposed) return;
        try
        {
            string json = JsonSerializer.Serialize(snapshot, _jsonOptions);
            _webView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
            // Ignore transient post failures during shutdown
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _webReady = false;
        _fanService.TelemetryUpdated -= OnTelemetryUpdated;
        _fanService.Dispose();
    }
}
