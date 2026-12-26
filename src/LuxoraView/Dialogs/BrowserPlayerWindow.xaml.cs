using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>Eingebettete Chromium-Wiedergabe (WebView2) für animiertes AVIF, WebM und andere Dateien, die der interne Decoder nicht animieren kann.</summary>
public partial class BrowserPlayerWindow : Window
{
    private readonly string _file;
    private string? _page;

    public static bool IsRuntimeAvailable
    {
        get
        {
            try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
            catch { return false; }
        }
    }

    public BrowserPlayerWindow(string file)
    {
        InitializeComponent();
        Loc.Apply(this);
        _file = file;
        Title = Path.GetFileName(file) + Loc.T(" – Wiedergabe");
        Loaded += async (_, _) => await InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null,
                Path.Combine(SettingsStore.Dir, "WebView2"));
            await Web.EnsureCoreWebView2Async(env);
            Web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            Web.CoreWebView2.Settings.IsStatusBarEnabled = false;

            // Eigene HTML-Seite: Bild/Video mittig, eingepasst, schwarzer Hintergrund, Mausrad-Zoom
            var ext = Path.GetExtension(_file).ToLowerInvariant();
            // AbsoluteUri kodiert z. B. das Apostroph nicht – in HTML-Attribut-Schreibweise bringen, damit ein Dateiname keinen Code einschleusen kann
            var uri = System.Net.WebUtility.HtmlEncode(new Uri(_file).AbsoluteUri);
            string media = ext == ".webm"
                ? $"<video id=\"m\" src=\"{uri}\" autoplay loop muted controls></video>"
                : $"<img id=\"m\" src=\"{uri}\">";
            var html = "<!doctype html><meta charset=utf-8><style>html,body{margin:0;height:100%;background:#000;overflow:hidden}" +
                       "#m{position:absolute;inset:0;margin:auto;max-width:100%;max-height:100%;transform-origin:center}</style>" + media +
                       "<script>let z=1;addEventListener('wheel',e=>{z=Math.min(32,Math.max(.1,z*(e.deltaY<0?1.15:1/1.15)));" +
                       "document.getElementById('m').style.transform='scale('+z+')'});</script>";
            var dir = Path.Combine(Path.GetTempPath(), "LuxoraView");
            Directory.CreateDirectory(dir);
            try { foreach (var old in Directory.GetFiles(dir, "player-*.html")) if (File.GetLastWriteTime(old) < DateTime.Now.AddDays(-1)) File.Delete(old); } catch { }
            // eigene Seite je Fenster (zwei Fenster überschreiben sich sonst gegenseitig)
            var page = Path.Combine(dir, "player-" + Guid.NewGuid().ToString("N") + ".html");
            File.WriteAllText(page, html);
            _page = page;
            Closed += (_, _) => { try { if (_page != null) File.Delete(_page); } catch { } };
            var pageUri = new Uri(page).AbsoluteUri;
            // nur lokale Dateien, keine Weiternavigation ins Netz
            Web.CoreWebView2.NavigationStarting += (_, e) =>
            {
                if (!e.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            Web.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
            Web.CoreWebView2.Navigate(pageUri);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Wiedergabe nicht möglich: ") + ex.Message, "LuxoraView");
            Close();
        }
    }
}
