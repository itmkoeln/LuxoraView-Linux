using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LuxoraView.Dialogs;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    // ---------------------------------------------------------------- Hilfe und Erststart-Tour
    public void ShowHelp(bool shortcutsFirst = true)
    {
        var w = new HelpWindow(shortcutsFirst) { Owner = OwnerWindow };
        w.ShowDialog();
        if (w.ShowTourRequested) ShowTour();
    }

    public void ShowTour()
    {
        new TourWindow { Owner = OwnerWindow }.ShowDialog();
        SettingsStore.Current.TourDone = true;
        try { SettingsStore.Save(); } catch { }
    }

    /// <summary>Beim allerersten Start einmal die kurze Einführung zeigen.</summary>
    public async Task MaybeShowTourAsync()
    {
        if (SettingsStore.Current.TourDone) return;
        await Task.Delay(900);
        if (SettingsStore.Current.TourDone || !IsLoaded) return;
        ShowTour();
    }

    // ---------------------------------------------------------------- Rechtsklick-Menü und seitliche Maustasten
    private void OnSurfaceRightClick(object sender, MouseButtonEventArgs e)
    {
        if (Surface.OverlayInteractive || RedactPanel.Visibility == Visibility.Visible) return;
        e.Handled = true;
        ShowContextMenu();
    }

    private void ShowContextMenu()
    {
        bool hasFile = _nav.Current != null && File.Exists(_nav.Current);
        bool hasBitmap = _current?.First != null;
        var m = new ContextMenu();
        m.Items.Add(Mi(Loc.T("Nächstes Bild"), "\uE893", () => _ = NextAsync(), "→", _nav.Count > 1));
        m.Items.Add(Mi(Loc.T("Vorheriges Bild"), "\uE892", () => _ = PreviousAsync(), "←", _nav.Count > 1));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Einpassen"), "\uE9A6", () => Surface.FitToWindow(), "0", hasBitmap));
        m.Items.Add(Mi(Loc.T("100 %"), "\uE71E", () => Surface.ActualSize(), "1", hasBitmap));
        m.Items.Add(Mi(Loc.T("Nach rechts drehen"), "\uE7AD", () => Surface.RotateBy(90), "R", hasBitmap));
        m.Items.Add(Mi(Loc.T("Nach links drehen"), "\uE7A7", () => Surface.RotateBy(-90), Loc.T("Umschalt") + "+R", hasBitmap));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Diashow starten"), "\uE768", () => ToggleSlideshow(), Loc.T("Leertaste"), _nav.Count > 1));
        m.Items.Add(Mi(Loc.T("Bilder vergleichen …"), "\uE8A9", () => _ = OpenCompareAsync(), "C", _nav.Count > 1));
        m.Items.Add(Mi(Loc.T("Aussortieren"), "\uE74D", () => _ = CullCurrentAsync(), Loc.T("Entf"), hasFile));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Bild kopieren"), "\uE8C8", CopyImageToClipboard, Loc.T("Strg+C"), hasBitmap));
        m.Items.Add(Mi(Loc.T("Im Explorer zeigen"), "\uE838", ShowInExplorer, Loc.T("Strg+L"), hasFile));
        if (EditorLocator.HasEditor)
            m.Items.Add(Mi(Loc.F("In {0} bearbeiten (Strg+E)", SettingsStore.Current.EditorName), "\uE70F", () => OnOpenEditor(this, new RoutedEventArgs()), null, hasFile));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Vollbild"), "\uE740", () => FullscreenToggleRequested?.Invoke(), "F11"));
        m.Items.Add(Mi(Loc.T("Hilfe und Tastenkürzel …"), "\uE897", () => ShowHelp(), "F1"));
        m.Items.Add(Mi(Loc.T("Menü …"), "\uE712", ShowMenu));
        m.PlacementTarget = Surface;
        m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        m.IsOpen = true;
    }

    /// <summary>Seitliche Maustasten blättern wie im Browser: zurück = vorheriges, vor = nächstes Bild.</summary>
    private async void OnViewerMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1) { e.Handled = true; await PreviousAsync(); }
        else if (e.ChangedButton == MouseButton.XButton2) { e.Handled = true; await NextAsync(); }
    }
}
