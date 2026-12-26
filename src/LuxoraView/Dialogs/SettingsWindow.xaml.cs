using System.Windows;
using System.Windows.Controls;
using LuxoraView.Services;
using Microsoft.Win32;

namespace LuxoraView.Dialogs;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        Loc.Apply(this);
        var s = SettingsStore.Current;

        SldOpacity.Value = Math.Round(s.FullscreenBackdropOpacity * 100);
        ChkFade.IsChecked = s.FilmstripAutoFade;
        TxtFade.Text = s.FadeDelayMs.ToString();
        SldThumb.Value = s.ThumbnailSize;
        TxtSlide.Text = s.SlideshowSeconds.ToString("0.#");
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
        ChkSlideAsk.IsChecked = s.SlideshowAsk;
        ChkIcc.IsChecked = s.ColorManage;
        ChkHw.IsChecked = s.HardwareAcceleration;
        ChkOcl.IsChecked = s.UseOpenCl;
        TxtThumbCache.Text = s.ThumbCacheMb.ToString();
        UpdateThumbCacheLabel();
        TxtEditor.Text = s.EditorPath;
        LblEditor.Text = string.IsNullOrEmpty(s.EditorPath) ? Loc.T("Kein Editor gefunden – Schaltfläche bleibt ausgeblendet.") : s.EditorName;

        FillOcrCombo(s.OcrLanguageTag);

        CmbUiLang.Items.Add(new LangItem("auto", Loc.T("Automatisch (Systemsprache)")));
        foreach (var (code, name) in Loc.Languages) CmbUiLang.Items.Add(new LangItem(code, name));
        CmbUiLang.SelectedItem = CmbUiLang.Items.Cast<LangItem>().FirstOrDefault(i => i.Code == s.UiLanguage) ?? CmbUiLang.Items[0];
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
        CmbOcr.SelectedItem = CmbOcr.Items.Cast<OcrItem>().FirstOrDefault(i => i.Tag == selectedTag) ?? CmbOcr.Items[0];
        var have = OcrService.InstalledWantedCodes();
        LblOcrPacks.Text = Loc.T("Installierte Sprachpakete: ") + (have.Count == 0 ? Loc.T("keine der Sprachen DE/EN/FR/ES/IT") : string.Join(", ", have.Select(c => c.ToUpperInvariant())));
    }

    private void OnInstallOcrPacks(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, Loc.T("Fehlende OCR-Sprachpakete (Deutsch, Englisch, Französisch, Spanisch, Italienisch) werden über Windows installiert. ") +
            Loc.T("Dafür sind Administratorrechte und eine Internetverbindung (Windows Update) nötig.\n\nJetzt installieren?"), Loc.T("OCR-Sprachpakete"),
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Cursor = System.Windows.Input.Cursors.Wait;
        var err = OcrService.InstallMissingLanguagePacks();
        Cursor = null;
        var cur = (CmbOcr.SelectedItem as OcrItem)?.Tag ?? OcrService.MultiTag;
        FillOcrCombo(cur);
        MessageBox.Show(this, err ?? Loc.T("Fertig. Falls Sprachen noch fehlen, LuxoraView neu starten."), Loc.T("OCR-Sprachpakete"),
            MessageBoxButton.OK, err == null ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void OnWinOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LblWinOpacity != null) LblWinOpacity.Text = $"{e.NewValue:0} %";
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LblOpacity != null) LblOpacity.Text = $"{e.NewValue:0} %";
    }

    private void OnThumbChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LblThumb != null) LblThumb.Text = $"{e.NewValue:0}";
    }

    private void OnBrowseEditor(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Loc.T("Programme (*.exe)|*.exe"), Title = Loc.T("Bildbearbeitungsprogramm wählen") };
        if (dlg.ShowDialog(this) == true)
        {
            TxtEditor.Text = dlg.FileName;
            LblEditor.Text = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
        }
    }

    private void UpdateThumbCacheLabel() => LblThumbCache.Text = Loc.F("belegt {0:0.#} MB", ThumbCache.SizeBytes() / 1048576.0);

    private void OnClearThumbCache(object sender, RoutedEventArgs e)
    {
        ThumbCache.Clear();
        UpdateThumbCacheLabel();
    }

    private void OnFindEditor(object sender, RoutedEventArgs e)
    {
        EditorLocator.EnsureLookup(force: true);
        var s = SettingsStore.Current;
        TxtEditor.Text = s.EditorPath;
        LblEditor.Text = string.IsNullOrEmpty(s.EditorPath) ? Loc.T("Affinity wurde nicht gefunden.") : $"Gefunden: {s.EditorName}";
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var s = SettingsStore.Current;
        s.FullscreenBackdropOpacity = SldOpacity.Value / 100.0;
        s.FilmstripAutoFade = ChkFade.IsChecked == true;
        if (int.TryParse(TxtFade.Text, out var fade)) s.FadeDelayMs = Math.Clamp(fade, 800, 20000);
        s.ThumbnailSize = (int)SldThumb.Value;
        if (double.TryParse(TxtSlide.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sec))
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
        if (int.TryParse(TxtThumbCache.Text.Trim(), out var tc)) s.ThumbCacheMb = Math.Clamp(tc, 0, 20000);
        s.EditorPath = TxtEditor.Text.Trim();
        s.EditorLookupDone = true;
        if (!string.IsNullOrEmpty(s.EditorPath) && string.IsNullOrEmpty(s.EditorName))
            s.EditorName = System.IO.Path.GetFileNameWithoutExtension(s.EditorPath);
        s.UiLanguage = (CmbUiLang.SelectedItem as LangItem)?.Code ?? "auto";
        s.OcrLanguageTag = (CmbOcr.SelectedItem as OcrItem)?.Tag ?? OcrService.MultiTag;
        SettingsStore.Save();
        DialogResult = true;
    }
}
