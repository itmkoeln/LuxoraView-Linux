using System.Windows;
using System.Windows.Threading;
using LuxoraView.Dialogs;
using LuxoraView.Services;
using IM = ImageMagick;

namespace LuxoraView;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // --- Kommandozeile (auch für Installer/Skripte) ---
        var args = e.Args;
        if (args.Contains("--register-all", StringComparer.OrdinalIgnoreCase))
        {
            FileAssociationService.Register(FormatCatalog.Formats.Where(f => f.InAssociations).Select(f => f.Ext), args.Contains("--claim-free", StringComparer.OrdinalIgnoreCase));
            Shutdown();
            return;
        }
        var regArg = args.FirstOrDefault(a => a.StartsWith("--register=", StringComparison.OrdinalIgnoreCase));
        if (regArg != null)
        {
            var list = regArg["--register=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            FileAssociationService.Register(list, args.Contains("--claim-free", StringComparer.OrdinalIgnoreCase));
            Shutdown();
            return;
        }
        if (args.Contains("--thumbs-handlers", StringComparer.OrdinalIgnoreCase))
        {
            FileAssociationService.SetThumbsHandlers(true);
            Shutdown();
            return;
        }
        if (args.Contains("--unregister-all", StringComparer.OrdinalIgnoreCase))
        {
            FileAssociationService.SetThumbsHandlers(false);
            FileAssociationService.UnregisterEverything();
            Shutdown();
            return;
        }

        var startArg = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        bool wantsDialog = args.Contains("--associations", StringComparer.OrdinalIgnoreCase);
        if (!wantsDialog && !SingleInstance.BecomePrimary())
        {
            if (SingleInstance.SendToPrimary(startArg)) { Shutdown(); return; }
            // Primärinstanz nicht erreichbar → als eigene Instanz weiterlaufen
        }

        DispatcherUnhandledException += OnUnhandled;

        SettingsStore.Load();
        Loc.Init(SettingsStore.Current.UiLanguage);
        EditorLocator.EnsureLookup();           // Erststart: Affinity suchen
        _ = Task.Run(ThumbCache.Trim);          // Miniaturen-Zwischenspeicher auf das Limit kürzen
        MagickSafety.Initialize();
        try { IM.OpenCL.IsEnabled = SettingsStore.Current.UseOpenCl; } catch { }

        TransferService.ConfirmNewHostKey = (host, keyType, fp) =>
            Current.Dispatcher.Invoke(() => MessageBox.Show(
                Loc.F("Unbekannter SFTP-Server\n\n{0}\nSchlüsseltyp: {1}\nFingerprint (SHA256): {2}\n\nDiesem Server vertrauen und den Schlüssel merken?", host, keyType, fp),
                Loc.T("SFTP – Hostkey prüfen"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        TransferService.HostKeyChanged = (host, keyType, fp) =>
            Current.Dispatcher.Invoke(() => MessageBox.Show(
                Loc.F("WARNUNG: Der Hostkey von {0} hat sich geändert!\n\nNeuer Fingerprint (SHA256): {1}\n\nDie Verbindung wurde abgelehnt (möglicher Man-in-the-Middle-Angriff). ", host, fp) +
                Loc.T("Ist der Serverwechsel beabsichtigt, den Eintrag unter %AppData%\\LuxoraView\\settings.json (PinnedHostKeys) löschen."),
                Loc.T("SFTP – Hostkey geändert"), MessageBoxButton.OK, MessageBoxImage.Warning));

        var path = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        var win = new MainWindow(path);

        if (args.Contains("--associations", StringComparer.OrdinalIgnoreCase))
            win.Loaded += (_, _) => new AssociationsWindow { Owner = win }.ShowDialog();

        MainWindow = win;
        win.Show();

        // weitere Starts leiten ihren Pfad an diese Instanz weiter → immer die zuletzt angeklickte Datei anzeigen
        SingleInstance.StartServer(p => Current.Dispatcher.InvokeAsync(async () =>
        {
            if (Current.MainWindow is MainWindow mw) await mw.OpenExternalAsync(p);
        }));
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var ex = e.Exception; var msg = ex.Message;
        for (var i = ex.InnerException; i != null; i = i.InnerException) msg += "\n→ " + i.Message;
        MessageBox.Show(msg, Loc.T("LuxoraView – unerwarteter Fehler"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
