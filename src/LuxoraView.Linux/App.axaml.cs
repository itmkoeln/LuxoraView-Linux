using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using LuxoraView.Dialogs;
using LuxoraView.Services;
using IM = ImageMagick;

namespace LuxoraView;

public partial class App : Application
{
    public static string[] StartArgs { get; set; } = Array.Empty<string>();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args is { Length: > 0 } ? desktop.Args : StartArgs;

            // --- Kommandozeile (auch für Installer/Skripte) ---
            if (args.Contains("--register-all", StringComparer.OrdinalIgnoreCase))
            {
                FileAssociationService.Register(
                    FormatCatalog.Formats.Where(f => f.InAssociations).Select(f => f.Ext),
                    args.Contains("--claim-free", StringComparer.OrdinalIgnoreCase));
                desktop.Shutdown();
                return;
            }
            var regArg = args.FirstOrDefault(a => a.StartsWith("--register=", StringComparison.OrdinalIgnoreCase));
            if (regArg != null)
            {
                var list = regArg["--register=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                FileAssociationService.Register(list, args.Contains("--claim-free", StringComparer.OrdinalIgnoreCase));
                desktop.Shutdown();
                return;
            }
            if (args.Contains("--thumbs-handlers", StringComparer.OrdinalIgnoreCase))
            {
                FileAssociationService.SetThumbsHandlers(true);
                desktop.Shutdown();
                return;
            }
            if (args.Contains("--unregister-all", StringComparer.OrdinalIgnoreCase))
            {
                FileAssociationService.SetThumbsHandlers(false);
                FileAssociationService.UnregisterEverything();
                desktop.Shutdown();
                return;
            }

            var startArg = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
            bool wantsDialog = args.Contains("--associations", StringComparer.OrdinalIgnoreCase);
            if (!wantsDialog && !SingleInstance.BecomePrimary())
            {
                if (SingleInstance.SendToPrimary(startArg))
                {
                    desktop.Shutdown();
                    return;
                }
                // Primärinstanz nicht erreichbar → als eigene Instanz weiterlaufen
            }

            Dispatcher.UIThread.UnhandledException += OnUnhandled;

            SettingsStore.Load();
            Loc.Init(SettingsStore.Current.UiLanguage);
            EditorLocator.EnsureLookup();
            _ = Task.Run(ThumbCache.Trim);
            MagickSafety.Initialize();
            try { IM.OpenCL.IsEnabled = SettingsStore.Current.UseOpenCl; } catch { }

            TransferService.ConfirmNewHostKey = (host, keyType, fp) =>
                Msg.ShowBlocking(
                    Loc.F("Unbekannter SFTP-Server\n\n{0}\nSchlüsseltyp: {1}\nFingerprint (SHA256): {2}\n\nDiesem Server vertrauen und den Schlüssel merken?", host, keyType, fp),
                    Loc.T("SFTP – Hostkey prüfen"), MsgButtons.YesNo, MsgIcon.Question) == MsgResult.Yes;

            TransferService.HostKeyChanged = (host, keyType, fp) =>
                Msg.ShowBlocking(
                    Loc.F("WARNUNG: Der Hostkey von {0} hat sich geändert!\n\nNeuer Fingerprint (SHA256): {1}\n\nDie Verbindung wurde abgelehnt (möglicher Man-in-the-Middle-Angriff). ", host, fp) +
                    Loc.F("Ist der Serverwechsel beabsichtigt, den Eintrag in {0} (PinnedHostKeys) löschen.", SettingsStore.FilePath),
                    Loc.T("SFTP – Hostkey geändert"), MsgButtons.Ok, MsgIcon.Warning);

            var win = new MainWindow(startArg);
            if (wantsDialog)
                win.Opened += async (_, _) => await new AssociationsWindow().ShowDialog(win);

            desktop.MainWindow = win;

            // weitere Starts leiten ihren Pfad an diese Instanz weiter → immer die zuletzt angeklickte Datei anzeigen
            SingleInstance.StartServer(p => Dispatcher.UIThread.Post(async () =>
            {
                if (desktop.MainWindow is MainWindow mw) await mw.OpenExternalAsync(p);
            }));
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var ex = e.Exception;
        var msg = ex.Message;
        for (var i = ex.InnerException; i != null; i = i.InnerException) msg += "\n→ " + i.Message;
        e.Handled = true;
        _ = Msg.ShowAsync(msg, Loc.T("LuxoraView – unerwarteter Fehler"), MsgButtons.Ok, MsgIcon.Error);
    }
}
