using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LuxoraView.Dialogs;
using LuxoraView.Services;
using Microsoft.Win32;

namespace LuxoraView.Views;

public partial class ViewerView
{
    // ---------------------------------------------------------------- Menü
    private void OnMenuClick(object sender, RoutedEventArgs e) => ShowMenu();

    public void ShowMenu()
    {
        var s = SettingsStore.Current;
        bool hasFile = _nav.Current != null && File.Exists(_nav.Current);
        bool hasBitmap = _current?.First != null;

        var m = new ContextMenu();
        m.Items.Add(Mi(Loc.T("Öffnen …"), "", OpenFileDialogAsync, Loc.T("Strg+O")));
        m.Items.Add(Mi(Loc.T("Dateipfad öffnen (im Explorer zeigen)"), "", ShowInExplorer, Loc.T("Strg+L"), hasFile));
        m.Items.Add(Mi(Loc.T("Dateipfad kopieren"), "", CopyPath, null, hasFile));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Bilder vergleichen …"), "\uE8A9", () => _ = OpenCompareAsync(), Loc.T("C"), _nav.Count > 1));
        if (_items.Any(i => i.IsMarked)) m.Items.Add(Mi(Loc.T("Markierungen aufheben"), "", ClearMarks));
        m.Items.Add(Mi(Loc.T("Diashow einrichten und starten …"), "\uE768", () => ToggleSlideshow(true), Loc.T("Umschalt+F5"), _nav.Count > 1 && !IsSlideshowRunning));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Drucken …"), "", PrintCurrent, Loc.T("Strg+P"), hasBitmap));
        m.Items.Add(Mi(Loc.T("Mehrere Bilder drucken …"), "\uE8A5", PrintMultiple, "", _nav.Count > 0));
        m.Items.Add(Mi(Loc.T("Scannen …"), "", ScanAsync));
        m.Items.Add(Mi(Loc.T("Text erkennen (OCR) & schwärzen …"), "", OpenRedactPanel, null, hasBitmap));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Per E-Mail senden …"), "", SendMail, null, hasFile));
        m.Items.Add(Mi(Loc.T("In Ordner / Cloud hochladen oder kopieren …"), "", OpenUploadDialog, null, hasFile));
        var def = s.UploadTargets.FirstOrDefault(t => t.Id == s.DefaultUploadTargetId);
        if (def != null)
            m.Items.Add(Mi(Loc.F("Schnell: nach „{0}“ kopieren", def.Name), "", () => QuickUploadAsync(def), null, hasFile));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Persönliche Informationen (Metadaten) entfernen …"), "", OpenMetadataDialog, null, hasFile));
        m.Items.Add(Mi(Loc.T("Drehung in Datei speichern"), "", SaveRotationAsync, null, hasFile && Surface.ViewRotation != 0));
        m.Items.Add(Mi(Loc.T("Bild in Zwischenablage kopieren"), "", CopyImageToClipboard, Loc.T("Strg+C"), hasBitmap));
        m.Items.Add(new Separator());

        m.Items.Add(Header(Loc.T("Sortierung (Vor/Zurück)")));
        foreach (var (mode, label) in new[]
        {
            (SortMode.Explorer, Loc.T("Wie im Explorer-Fenster (falls geöffnet)")),
            (SortMode.Name, Loc.T("Name")),
            (SortMode.Modified, Loc.T("Änderungsdatum")),
            (SortMode.Created, Loc.T("Erstelldatum")),
            (SortMode.Size, Loc.T("Größe")),
            (SortMode.Type, Loc.T("Typ"))
        })
        {
            var item = Mi(label, "", () => ApplySort(mode, s.SortDescending), null, true, s.SortMode == mode);
            m.Items.Add(item);
        }
        m.Items.Add(Mi(Loc.T("Absteigend"), "", () => ApplySort(s.SortMode, !s.SortDescending), null, s.SortMode != SortMode.Explorer, s.SortDescending));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Dateizuordnungen …"), "", OpenAssociations));
        m.Items.Add(Mi(Loc.T("Einstellungen …"), "", OpenSettings));
        m.Items.Add(Mi(Loc.T("HDR-Ansicht …"), "\uE706", OpenHdrView, "H", _nav.Count > 0));
        m.Items.Add(Mi(Loc.T("RAW-Entwicklung …"), "\uE790", ToggleDevelopPanel, "D", IsRawCurrent));
        m.Items.Add(Mi(Loc.T("Histogramm und Bildinfo"), "\uE9D9", ToggleInfoPanel, "I", true, InfoPanelVisible));
        m.Items.Add(Mi(Loc.T("Hilfe und Tastenkürzel …"), "\uE897", () => ShowHelp(), "F1"));
        m.Items.Add(Mi(Loc.T("Einführung zeigen"), "", ShowTour));
        m.Items.Add(Mi(Loc.T("Über LuxoraView"), "", ShowAbout));

        m.PlacementTarget = BtnMenu;
        m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        BtnMenu.ContextMenu = m;
        m.IsOpen = true;
    }

    private static string SortLabel(SortMode m) => m switch
    {
        SortMode.Name => "Name",
        SortMode.Modified => "Änderungsdatum",
        SortMode.Created => "Erstelldatum",
        SortMode.Size => "Größe",
        SortMode.Type => "Typ",
        _ => "Wie im Explorer-Fenster (falls geöffnet)"
    };

    private MenuItem Mi(string header, string glyph, Action click, string? gesture = null, bool enabled = true, bool? check = null)
    {
        var mi = new MenuItem { Header = header, IsEnabled = enabled, InputGestureText = gesture ?? "" };
        if (!string.IsNullOrEmpty(glyph))
            mi.Icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 15, Foreground = (Brush)FindResource("TextBrush") };
        if (check.HasValue) { mi.IsCheckable = true; mi.IsChecked = check.Value; }
        mi.Click += (_, _) => click();
        return mi;
    }

    private static MenuItem Header(string text) => new()
    {
        Header = text, IsEnabled = false, Opacity = 1,
        Foreground = (Brush)Application.Current.FindResource("TextDimBrush"),
        FontSize = 11
    };

    private void ApplySort(SortMode mode, bool desc)
    {
        _nav.SetSort(mode, desc);
        SettingsStore.Save();
        RebuildFilmstrip();
        SyncFilmstripSelection();
        UpdateInfo();
        ShowToast(mode == SortMode.Explorer
            ? (_nav.UsedExplorerOrder ? Loc.T("Sortierung: wie im Explorer-Fenster") : Loc.T("Kein passendes Explorer-Fenster offen – Sortierung nach Name"))
            : Loc.F("Sortierung: {0}", Loc.T(SortLabel(mode)) + (desc ? Loc.T(" (absteigend)") : "")));
    }

    // ---------------------------------------------------------------- Datei
    public async void OpenFileDialogAsync()
    {
        var dlg = new OpenFileDialog { Filter = FormatCatalog.OpenFileDialogFilter(), Title = "Bild öffnen" };
        if (_nav.Directory != null) dlg.InitialDirectory = _nav.Directory;
        if (dlg.ShowDialog(OwnerWindow) == true) await OpenPathAsync(dlg.FileName);
    }

    public void ShowInExplorer()
    {
        var p = _nav.Current;
        if (p == null) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{p}\"") { UseShellExecute = true }); }
        catch (Exception ex) { ShowToast(ex.Message); }
    }

    private void CopyPath()
    {
        if (_nav.Current == null) return;
        try { Clipboard.SetText(_nav.Current); ShowToast(Loc.T("Dateipfad kopiert")); } catch { }
    }

    public void CopyImageToClipboard()
    {
        var bmp = GetDisplayedBitmap();
        if (bmp == null) return;
        try { Clipboard.SetImage(bmp); ShowToast(Loc.T("Bild in die Zwischenablage kopiert")); } catch (Exception ex) { ShowToast(ex.Message); }
    }

    private void OnOpenEditor(object sender, RoutedEventArgs e)
    {
        var p = _nav.Current;
        if (p == null || !EditorLocator.HasEditor) return;
        try { EditorLocator.Open(p); ShowToast(Loc.F("An {0} übergeben", SettingsStore.Current.EditorName)); }
        catch (Exception ex) { ShowToast(Loc.T("Editor konnte nicht gestartet werden: ") + ex.Message); }
    }

    // ---------------------------------------------------------------- Drucken / Scannen / Mail
    public void PrintMultiple()
    {
        if (_nav.Count == 0) return;
        try { ShowDialogOwned(new ContactSheetWindow(_nav.Files.ToList(), _nav.Current)); }
        catch (Exception ex) { ShowToast(Loc.T("Drucken fehlgeschlagen: ") + ex.Message); }
    }

    public void PrintCurrent()
    {
        var bmp = GetDisplayedBitmap();
        if (bmp == null) return;
        if (SettingsStore.Current.PrintPhotoStyle)
        {
            try { ShowDialogOwned(new PrintWindow(bmp, Path.GetFileName(_nav.Current ?? "Bild"))); }
            catch (Exception ex) { ShowToast(Loc.T("Drucken fehlgeschlagen: ") + ex.Message); }
            return;
        }
        try
        {
            var dlg = new PrintDialog();
            if (dlg.ShowDialog() != true) return;

            double pw = dlg.PrintableAreaWidth, ph = dlg.PrintableAreaHeight;
            // Quer-Bild auf Hochformat-Seite (oder umgekehrt) -> Bild drehen, um das Papier auszunutzen
            if ((pw > ph) != (bmp.PixelWidth > bmp.PixelHeight)) bmp = ImageOps.Rotate(bmp, 90);

            double margin = 24;
            double availW = Math.Max(10, pw - 2 * margin), availH = Math.Max(10, ph - 2 * margin);
            double scale = Math.Min(availW / bmp.PixelWidth, availH / bmp.PixelHeight);
            double dw = bmp.PixelWidth * scale, dh = bmp.PixelHeight * scale;

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
                dc.DrawImage(bmp, new Rect((pw - dw) / 2, (ph - dh) / 2, dw, dh));
            dlg.PrintVisual(dv, "LuxoraView – " + Path.GetFileName(_nav.Current ?? "Bild"));
        }
        catch (Exception ex) { ShowToast(Loc.T("Drucken fehlgeschlagen: ") + ex.Message); }
    }

    public async void ScanAsync()
    {
        try
        {
            var result = ScanService.Acquire();
            if (result == null) { ShowToast(Loc.T("Scan abgebrochen")); return; }
            await OpenPathAsync(result);
            ShowToast(Loc.T("Scan gespeichert: ") + result);
        }
        catch (Exception ex)
        {
            MessageBox.Show(OwnerWindow, Loc.T("Scannen nicht möglich:\n") + ex.Message, "LuxoraView", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void SendMail()
    {
        var p = _nav.Current;
        if (p == null) return;
        var res = MailService.Send(p);
        ShowToast(res);
    }

    // ---------------------------------------------------------------- Upload / Kopieren
    private void OpenUploadDialog()
    {
        var p = _nav.Current;
        if (p == null) return;
        ShowDialogOwned(new UploadWindow(p));
    }

    private async void QuickUploadAsync(UploadTarget target)
    {
        var p = _nav.Current;
        if (p == null) return;
        ShowToast(Loc.F("Übertrage nach „{0}“ …", target.Name));
        try
        {
            await TransferService.UploadAsync(target, p, null, CancellationToken.None);
            ShowToast(Loc.F("Übertragen nach „{0}“ ✔", target.Name));
        }
        catch (Exception ex)
        {
            MessageBox.Show(OwnerWindow, ex.Message, Loc.T("Übertragung fehlgeschlagen"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------------------------------------------------------------- Metadaten / Drehung speichern
    private async void OpenMetadataDialog()
    {
        var p = _nav.Current;
        if (p == null) return;
        var w = new MetadataWindow(p);
        ShowDialogOwned(w);
        if (w.FileChanged) await ReloadCurrentAsync();
    }

    private async Task ReloadCurrentAsync()
    {
        if (_nav.Current == null) return;
        _preload.Remove(_nav.Current);
        _nav.Refresh();
        RebuildFilmstrip();
        await ShowCurrentAsync();
    }

    private async void SaveRotationAsync()
    {
        var p = _nav.Current;
        if (p == null || Surface.ViewRotation == 0) return;
        var (ok, msg) = await RotationSaver.SaveAsync(p, Surface.ViewRotation, OwnerWindow);
        ShowToast(msg);
        if (ok) await ReloadCurrentAsync();
    }

    // ---------------------------------------------------------------- Dialoge
    private void OpenAssociations() => ShowDialogOwned(new AssociationsWindow());

    private void OpenSettings()
    {
        var w = new SettingsWindow();
        ShowDialogOwned(w);
        ApplySettingsToUi();
        RestartFadeTimer();
        if (_nav.Directory != null) { RebuildFilmstrip(); SyncFilmstripSelection(); }
    }

    private static string AppVersionText()
    {
        var v = typeof(ViewerView).Assembly.GetName().Version;
        return v == null ? "1.33" : $"{v.Major}.{v.Minor}";
    }

    private void ShowAbout() => ShowDialogOwned(new AboutWindow());

    private async void InstallGhostscriptAsync()
    {
        var ok = MessageBox.Show(Window.GetWindow(this),
            Loc.T("Ghostscript (Artifex, AGPL) wird über den Windows-Paketmanager winget installiert; dafür erscheint eine Administrator-Abfrage.\n\nJetzt installieren?"),
            "Ghostscript", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;
        var err = await GhostscriptService.InstallAsync();
        if (err == null) { ShowToast(Loc.T("Ghostscript installiert – EPS-Datei neu öffnen.")); return; }
        if (MessageBox.Show(Window.GetWindow(this), err + Loc.T("\n\nDownload-Seite im Browser öffnen?"), "Ghostscript", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            Process.Start(new ProcessStartInfo(GhostscriptService.DownloadUrl) { UseShellExecute = true });
    }
}
