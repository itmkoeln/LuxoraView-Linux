using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using LuxoraView.Dialogs;
using LuxoraView.Platform;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    // ---------------------------------------------------------------- Menü
    private void OnMenuClick(object? sender, RoutedEventArgs e) => ShowMenu();

    public void ShowMenu()
    {
        var s = SettingsStore.Current;
        bool hasFile = _nav.Current != null && File.Exists(_nav.Current);
        bool hasBitmap = _current?.First != null;

        var m = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        m.Opened += (_, _) => _menuOpen = true;
        m.Closed += (_, _) => { _menuOpen = false; RestartFadeTimer(); };

        m.Items.Add(Mi(Loc.T("Öffnen …"), Symbol.FolderOpen, OpenFileDialogAsync, new KeyGesture(Key.O, KeyModifiers.Control)));
        m.Items.Add(Mi(Loc.T("Dateipfad öffnen (im Explorer zeigen)"), Symbol.Folder, ShowInExplorer, new KeyGesture(Key.L, KeyModifiers.Control), hasFile));
        m.Items.Add(Mi(Loc.T("Dateipfad kopieren"), Symbol.Copy, CopyPath, null, hasFile));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Bilder vergleichen …"), Symbol.LayoutColumnTwo, () => _ = OpenCompareAsync(), new KeyGesture(Key.C), _nav.Count > 1));
        if (_items.Any(i => i.IsMarked)) m.Items.Add(Mi(Loc.T("Markierungen aufheben"), null, ClearMarks));
        m.Items.Add(Mi(Loc.T("Diashow einrichten und starten …"), Symbol.Play, () => ToggleSlideshow(true), new KeyGesture(Key.F5, KeyModifiers.Shift), _nav.Count > 1 && !IsSlideshowRunning));
        if (InCullFolder)
            m.Items.Add(Mi(Loc.T("Zurückholen (in den Ordner darüber)"), Symbol.ArrowUndo, RestoreCurrent, null, hasFile));
        else
        {
            m.Items.Add(Mi(Loc.T("Aussortieren"), Symbol.Delete, () => _ = CullCurrentAsync(), new KeyGesture(Key.Delete), hasFile));
            m.Items.Add(Mi(Loc.T("Aussortierte Bilder ansehen"), Symbol.Folder, ShowCulled, null, _nav.Directory != null));
        }
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Drucken …"), Symbol.Print, PrintCurrent, new KeyGesture(Key.P, KeyModifiers.Control), hasBitmap));
        m.Items.Add(Mi(Loc.T("Mehrere Bilder drucken …"), Symbol.Grid, PrintMultiple, null, _nav.Count > 0));
        m.Items.Add(Mi(Loc.T("Scannen …"), Symbol.Scan, ScanAsync));
        m.Items.Add(Mi(Loc.T("Text erkennen (OCR) & schwärzen …"), Symbol.EyeOff, OpenRedactPanel, null, hasBitmap));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Per E-Mail senden …"), Symbol.Mail, SendMail, null, hasFile));
        m.Items.Add(Mi(Loc.T("In Ordner / Cloud hochladen oder kopieren …"), Symbol.CloudArrowUp, OpenUploadDialog, null, hasFile));
        var def = s.UploadTargets.FirstOrDefault(t => t.Id == s.DefaultUploadTargetId);
        if (def != null)
            m.Items.Add(Mi(Loc.F("Schnell: nach „{0}“ kopieren", def.Name), Symbol.Copy, () => QuickUploadAsync(def), null, hasFile));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Persönliche Informationen (Metadaten) entfernen …"), Symbol.ShieldDismiss, OpenMetadataDialog, null, hasFile));
        m.Items.Add(Mi(Loc.T("Drehung in Datei speichern"), Symbol.Save, SaveRotationAsync, null, hasFile && Surface.ViewRotation != 0));
        m.Items.Add(Mi(Loc.T("Bild in Zwischenablage kopieren"), Symbol.Copy, CopyImageToClipboard, new KeyGesture(Key.C, KeyModifiers.Control), hasBitmap));
        m.Items.Add(new Separator());

        m.Items.Add(Header(Loc.T("Sortierung (Vor/Zurück)")));
        foreach (var (mode, label) in new[]
        {
            (SortMode.Name, Loc.T("Name")),
            (SortMode.Modified, Loc.T("Änderungsdatum")),
            (SortMode.Created, Loc.T("Erstelldatum")),
            (SortMode.Size, Loc.T("Größe")),
            (SortMode.Type, Loc.T("Typ"))
        })
        {
            bool isCurrent = s.SortMode == mode || (mode == SortMode.Name && s.SortMode == SortMode.Explorer);
            m.Items.Add(Mi(label, null, () => ApplySort(mode, s.SortDescending), null, true, isCurrent));
        }
        m.Items.Add(Mi(Loc.T("Absteigend"), null, () => ApplySort(s.SortMode, !s.SortDescending), null, true, s.SortDescending));
        m.Items.Add(new Separator());

        m.Items.Add(Mi(Loc.T("Dateizuordnungen …"), Symbol.Apps, OpenAssociations));
        m.Items.Add(Mi(Loc.T("Einstellungen …"), Symbol.Settings, OpenSettings));
        m.Items.Add(Mi(Loc.T("HDR-Ansicht …"), Symbol.BrightnessHigh, OpenHdrView, new KeyGesture(Key.H), _nav.Count > 0));
        m.Items.Add(Mi(Loc.T("RAW-Entwicklung …"), Symbol.Options, ToggleDevelopPanel, new KeyGesture(Key.D), IsRawCurrent));
        m.Items.Add(Mi(Loc.T("Histogramm und Bildinfo"), Symbol.DataHistogram, ToggleInfoPanel, new KeyGesture(Key.I), true, InfoPanelVisible));
        m.Items.Add(Mi(Loc.T("Hilfe und Tastenkürzel …"), Symbol.QuestionCircle, () => ShowHelp(), new KeyGesture(Key.F1)));
        m.Items.Add(Mi(Loc.T("Einführung zeigen"), null, ShowTour));
        m.Items.Add(Mi(Loc.T("Über LuxoraView"), Symbol.Info, ShowAbout));

        m.ShowAt(BtnMenu);
    }

    private static string SortLabel(SortMode m) => m switch
    {
        SortMode.Name => "Name",
        SortMode.Modified => "Änderungsdatum",
        SortMode.Created => "Erstelldatum",
        SortMode.Size => "Größe",
        SortMode.Type => "Typ",
        _ => "Name"
    };

    private static MenuItem Mi(string header, Symbol? icon, Action click, KeyGesture? gesture = null, bool enabled = true, bool? check = null)
    {
        var mi = new MenuItem { Header = header, IsEnabled = enabled, InputGesture = gesture };
        if (check == true)
            mi.Icon = new SymbolIcon { Symbol = Symbol.Checkmark, FontSize = 15 };
        else if (icon.HasValue)
            mi.Icon = new SymbolIcon { Symbol = icon.Value, FontSize = 15 };
        mi.Click += (_, _) => click();
        return mi;
    }

    private static MenuItem Header(string text)
    {
        var mi = new MenuItem { Header = text, IsEnabled = false };
        mi.Classes.Add("sectionHeader");
        return mi;
    }

    private void ApplySort(SortMode mode, bool desc)
    {
        _nav.SetSort(mode, desc);
        SettingsStore.Save();
        RebuildFilmstrip();
        SyncFilmstripSelection();
        UpdateInfo();
        ShowToast(Loc.F("Sortierung: {0}", Loc.T(SortLabel(mode)) + (desc ? Loc.T(" (absteigend)") : "")));
    }

    // ---------------------------------------------------------------- Datei
    public async void OpenFileDialogAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        IStorageFolder? startFolder = null;
        if (_nav.Directory != null)
        {
            try { startFolder = await top.StorageProvider.TryGetFolderFromPathAsync(_nav.Directory); } catch { }
        }
        var patterns = FormatCatalog.Formats.Select(f => "*." + f.Ext).Distinct().ToArray();
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("Bild öffnen"),
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
            FileTypeFilter = new[]
            {
                new FilePickerFileType(Loc.T("Alle unterstützten Bilder")) { Patterns = patterns },
                FilePickerFileTypes.All
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) await OpenPathAsync(path);
    }

    public async void ShowInExplorer()
    {
        var p = _nav.Current;
        if (p == null) return;
        try { await DesktopIntegration.ShowInFileManagerAsync(p); }
        catch (Exception ex) { ShowToast(ex.Message); }
    }

    private async void CopyPath()
    {
        var p = _nav.Current;
        var cb = TopLevel.GetTopLevel(this)?.Clipboard;
        if (p == null || cb == null) return;
        try { await cb.SetTextAsync(p); ShowToast(Loc.T("Dateipfad kopiert")); } catch { }
    }

    private static readonly DataFormat<byte[]> PngClipboardFormat = DataFormat.CreateBytesPlatformFormat("image/png");
    private static readonly DataFormat<byte[]> UriListClipboardFormat = DataFormat.CreateBytesPlatformFormat("text/uri-list");

    public async void CopyImageToClipboard()
    {
        var bmp = GetDisplayedBitmap();
        var cb = TopLevel.GetTopLevel(this)?.Clipboard;
        if (bmp == null || cb == null) return;
        try
        {
            using var ms = new MemoryStream();
            bmp.Save(ms);
            var item = new DataTransferItem();
            item.Set(PngClipboardFormat, ms.ToArray());
            if (_nav.Current != null && File.Exists(_nav.Current))
                item.Set(UriListClipboardFormat, Encoding.UTF8.GetBytes(new Uri(Path.GetFullPath(_nav.Current)).AbsoluteUri + "\r\n"));
            var data = new DataTransfer();
            data.Add(item);
            await cb.SetDataAsync(data);
            ShowToast(Loc.T("Bild in die Zwischenablage kopiert"));
        }
        catch (Exception ex) { ShowToast(ex.Message); }
    }

    private void OnOpenEditor(object? sender, RoutedEventArgs e)
    {
        var p = _nav.Current;
        if (p == null || !EditorLocator.HasEditor) return;
        try
        {
            EditorLocator.Open(p);
            var name = string.IsNullOrWhiteSpace(SettingsStore.Current.EditorName) ? "Editor" : SettingsStore.Current.EditorName;
            ShowToast(Loc.F("An {0} übergeben", name));
        }
        catch (Exception ex) { ShowToast(Loc.T("Editor konnte nicht gestartet werden: ") + ex.Message); }
    }

    // ---------------------------------------------------------------- Drucken / Scannen / Mail
    public async void PrintMultiple()
    {
        if (_nav.Count == 0) return;
        try { await ShowDialogOwnedAsync(new ContactSheetWindow(_nav.Files.ToList(), _nav.Current)); }
        catch (Exception ex) { ShowToast(Loc.T("Drucken fehlgeschlagen: ") + ex.Message); }
    }

    public async void PrintCurrent()
    {
        var bmp = GetDisplayedBitmap();
        if (bmp == null) return;
        try
        {
            var title = Path.GetFileName(_nav.Current ?? "Bild");
            if (OwnerWindow is { } owner) await PrintWindow.ShowOrPrintAsync(owner, bmp, title);
            else await PrintWindow.PrintStandardAsync(bmp, title);
        }
        catch (Exception ex) { ShowToast(Loc.T("Drucken fehlgeschlagen: ") + ex.Message); }
    }

    public async void ScanAsync()
    {
        try
        {
            var result = await Task.Run(() => ScanService.Acquire());
            if (result == null) { ShowToast(Loc.T("Scan abgebrochen")); return; }
            await OpenPathAsync(result);
            ShowToast(Loc.T("Scan gespeichert: ") + result);
        }
        catch (Exception ex)
        {
            await Msg.ShowAsync(OwnerWindow, Loc.T("Scannen nicht möglich:\n") + ex.Message, "LuxoraView", MsgButtons.Ok, MsgIcon.Warning);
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
    private async void OpenUploadDialog()
    {
        var p = _nav.Current;
        if (p == null) return;
        await ShowDialogOwnedAsync(new UploadWindow(p));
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
            await Msg.ShowAsync(OwnerWindow, ex.Message, Loc.T("Übertragung fehlgeschlagen"), MsgButtons.Ok, MsgIcon.Warning);
        }
    }

    // ---------------------------------------------------------------- Metadaten / Drehung speichern
    private async void OpenMetadataDialog()
    {
        var p = _nav.Current;
        if (p == null) return;
        var w = new MetadataWindow(p);
        await ShowDialogOwnedAsync(w);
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
    private async void OpenAssociations() => await ShowDialogOwnedAsync(new AssociationsWindow());

    private async void OpenSettings()
    {
        var w = new SettingsWindow();
        await ShowDialogOwnedAsync(w);
        ApplySettingsToUi();
        RestartFadeTimer();
        if (_nav.Directory != null) { RebuildFilmstrip(); SyncFilmstripSelection(); }
    }

    private async void ShowAbout() => await ShowDialogOwnedAsync(new AboutWindow());

    private async void InstallGhostscriptAsync()
    {
        var err = await GhostscriptService.InstallAsync();
        if (err == null) { ShowToast(Loc.T("Ghostscript installiert – EPS-Datei neu öffnen.")); return; }
        var open = await Msg.ShowAsync(OwnerWindow, err + Loc.T("\n\nDownload-Seite im Browser öffnen?"),
            "Ghostscript", MsgButtons.YesNo, MsgIcon.Warning);
        if (open == MsgResult.Yes) Proc.Open(GhostscriptService.DownloadUrl);
    }
}
