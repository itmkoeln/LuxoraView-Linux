using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        Loc.Apply(this);
        var s = SettingsStore.Current;

        SldOpacity.Value = Math.Round(s.FullscreenBackdropOpacity * 100);
        LblOpacity.Text = $"{SldOpacity.Value:0} %";

        ChkFade.IsChecked = s.FilmstripAutoFade;
        TxtFade.Text = s.FadeDelayMs.ToString();

        SldThumb.Value = s.ThumbnailSize;
        LblThumb.Text = $"{SldThumb.Value:0}";

        TxtSlide.Text = s.SlideshowSeconds.ToString("0.#", CultureInfo.CurrentCulture);
        ChkLoop.IsChecked = s.SlideshowLoop;
        ChkUpscale.IsChecked = s.UpscaleInWindow;
        ChkPrintStyle.IsChecked = s.PrintPhotoStyle;

        CmbPreload.Items.Add(Loc.T("Aus"));
        CmbPreload.Items.Add(Loc.T("1 Bild je Seite"));
        CmbPreload.Items.Add(Loc.T("2 Bilder je Seite"));
        CmbPreload.Items.Add(Loc.T("3 Bilder je Seite"));
        CmbPreload.SelectedIndex = Math.Clamp(s.PreloadCount, 0, 3);

        ChkWinTrans.IsChecked = s.WindowTransparency;
        SldWinOpacity.Value = Math.Round(s.WindowBackdropOpacity * 100);
        LblWinOpacity.Text = $"{SldWinOpacity.Value:0} %";

        ChkSlideAsk.IsChecked = s.SlideshowAsk;
        ChkIcc.IsChecked = s.ColorManage;
        ChkHw.IsChecked = s.HardwareAcceleration;
        ChkOcl.IsChecked = s.UseOpenCl;
        TxtThumbCache.Text = s.ThumbCacheMb.ToString();
        UpdateThumbCacheLabel();
        TxtEditor.Text = s.EditorPath;
        LblEditor.Text = string.IsNullOrEmpty(s.EditorPath)
            ? Loc.T("Kein Editor gefunden – Schaltfläche bleibt ausgeblendet.")
            : s.EditorName;

        FillOcrCombo(s.OcrLanguageTag);
        RefreshGhostscriptStatus();

        CmbUiLang.Items.Add(new LangItem("auto", Loc.T("Automatisch (Systemsprache)")));
        foreach (var (code, name) in Loc.Languages) CmbUiLang.Items.Add(new LangItem(code, name));
        CmbUiLang.SelectedItem = CmbUiLang.Items.OfType<LangItem>().FirstOrDefault(i => i.Code == s.UiLanguage)
                                 ?? CmbUiLang.Items[0];
    }

    private sealed record LangItem(string Code, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record OcrItem(string Tag)
    {
        public override string ToString() => OcrService.LabelFor(Tag);
    }

    private void FillOcrCombo(string selectedTag)
    {
        CmbOcr.Items.Clear();
        CmbOcr.Items.Add(new OcrItem(OcrService.MultiTag));
        CmbOcr.Items.Add(new OcrItem(""));
        foreach (var tag in OcrService.AvailableLanguageTags()) CmbOcr.Items.Add(new OcrItem(tag));
        CmbOcr.SelectedItem = CmbOcr.Items.OfType<OcrItem>().FirstOrDefault(i => i.Tag == selectedTag)
                              ?? CmbOcr.Items[0];

        var have = OcrService.InstalledWantedCodes();
        LblOcrPacks.Text = Loc.T("Installierte Sprachpakete: ") + (have.Count == 0
            ? Loc.T("keine der Sprachen DE/EN/FR/ES/IT")
            : string.Join(", ", have.Select(c => c.ToUpperInvariant())));
    }

    private void RefreshGhostscriptStatus()
    {
        bool installed = GhostscriptService.IsInstalled();
        LblGhostscript.Text = installed
            ? Loc.T("Ghostscript ist installiert (PDF, AI, PS und EPS in voller Auflösung).")
            : Loc.T("Ghostscript ist nicht installiert. Für PDF, AI, PS und EPS in voller Auflösung bitte das Paket „ghostscript“ über den Paketmanager installieren.");
        BtnGhostscript.IsVisible = !installed;
    }

    private async void OnInstallGhostscript(object? sender, RoutedEventArgs e)
    {
        BtnGhostscript.IsEnabled = false;
        try
        {
            var err = await GhostscriptService.InstallAsync();
            RefreshGhostscriptStatus();
            await Msg.ShowAsync(
                this,
                err ?? Loc.T("Ghostscript installiert."),
                "Ghostscript",
                MsgButtons.Ok,
                err == null ? MsgIcon.Info : MsgIcon.Warning);
        }
        finally
        {
            BtnGhostscript.IsEnabled = true;
        }
    }

    private void OnWinOpacityChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (LblWinOpacity != null) LblWinOpacity.Text = $"{e.NewValue:0} %";
    }

    private void OnOpacityChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (LblOpacity != null) LblOpacity.Text = $"{e.NewValue:0} %";
    }

    private void OnThumbChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (LblThumb != null) LblThumb.Text = $"{e.NewValue:0}";
    }

    private async void OnBrowseEditor(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("Bildbearbeitungsprogramm wählen"),
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType(Loc.T("Alle Dateien")) { Patterns = new[] { "*" } }
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
        {
            TxtEditor.Text = path;
            LblEditor.Text = Path.GetFileNameWithoutExtension(path);
        }
    }

    private void UpdateThumbCacheLabel() =>
        LblThumbCache.Text = Loc.F("belegt {0:0.#} MB", ThumbCache.SizeBytes() / 1048576.0);

    private void OnClearThumbCache(object? sender, RoutedEventArgs e)
    {
        ThumbCache.Clear();
        UpdateThumbCacheLabel();
    }

    private void OnFindEditor(object? sender, RoutedEventArgs e)
    {
        EditorLocator.EnsureLookup(force: true);
        var s = SettingsStore.Current;
        TxtEditor.Text = s.EditorPath;
        LblEditor.Text = string.IsNullOrEmpty(s.EditorPath)
            ? Loc.T("Kein Bildbearbeitungsprogramm gefunden.")
            : Loc.F("Gefunden: {0}", s.EditorName);
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        var s = SettingsStore.Current;
        s.FullscreenBackdropOpacity = SldOpacity.Value / 100.0;
        s.FilmstripAutoFade = ChkFade.IsChecked == true;
        if (int.TryParse(TxtFade.Text, out var fade)) s.FadeDelayMs = Math.Clamp(fade, 800, 20000);
        s.ThumbnailSize = (int)SldThumb.Value;
        var slideText = (TxtSlide.Text ?? "").Replace(',', '.');
        if (double.TryParse(slideText, NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
            s.SlideshowSeconds = Math.Clamp(sec, 1, 600);
        s.SlideshowLoop = ChkLoop.IsChecked == true;
        s.UpscaleInWindow = ChkUpscale.IsChecked == true;
        s.PrintPhotoStyle = ChkPrintStyle.IsChecked == true;
        s.PreloadCount = Math.Max(0, CmbPreload.SelectedIndex);
        s.WindowTransparency = ChkWinTrans.IsChecked == true;
        s.WindowBackdropOpacity = SldWinOpacity.Value / 100.0;
        s.SlideshowAsk = ChkSlideAsk.IsChecked == true;
        s.ColorManage = ChkIcc.IsChecked == true;
        s.HardwareAcceleration = ChkHw.IsChecked == true;
        s.UseOpenCl = ChkOcl.IsChecked == true;
        if (int.TryParse((TxtThumbCache.Text ?? "").Trim(), out var tc))
            s.ThumbCacheMb = Math.Clamp(tc, 0, 20000);
        s.EditorPath = (TxtEditor.Text ?? "").Trim();
        s.EditorLookupDone = true;
        if (!string.IsNullOrEmpty(s.EditorPath) && string.IsNullOrEmpty(s.EditorName))
            s.EditorName = Path.GetFileNameWithoutExtension(s.EditorPath);
        s.UiLanguage = (CmbUiLang.SelectedItem as LangItem)?.Code ?? "auto";
        s.OcrLanguageTag = (CmbOcr.SelectedItem as OcrItem)?.Tag ?? OcrService.MultiTag;
        SettingsStore.Save();
        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
