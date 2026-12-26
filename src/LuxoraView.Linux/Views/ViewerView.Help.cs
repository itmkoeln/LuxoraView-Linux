using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FluentIcons.Common;
using LuxoraView.Dialogs;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    // ---------------------------------------------------------------- Hilfe und Erststart-Tour
    public async void ShowHelp(bool shortcutsFirst = true)
    {
        var w = new HelpWindow(shortcutsFirst);
        await ShowDialogOwnedAsync(w);
        if (w.ShowTourRequested) await ShowTourAsync();
    }

    public async void ShowTour() => await ShowTourAsync();

    public async Task ShowTourAsync()
    {
        await ShowDialogOwnedAsync(new TourWindow());
        SettingsStore.Current.TourDone = true;
        try { SettingsStore.Save(); } catch { }
    }

    /// <summary>Beim allerersten Start einmal die kurze Einführung zeigen.</summary>
    public async Task MaybeShowTourAsync()
    {
        if (SettingsStore.Current.TourDone) return;
        await Task.Delay(900);
        if (SettingsStore.Current.TourDone || !IsLoaded) return;
        await ShowTourAsync();
    }

    // ---------------------------------------------------------------- Rechtsklick-Menü und seitliche Maustasten
    private void OnSurfaceRightClick(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right) return;
        if (Surface.OverlayInteractive || RedactPanel.IsVisible) return;
        e.Handled = true;
        ShowContextMenu();
    }

    private void ShowContextMenu()
    {
        bool hasFile = _nav.Current != null && File.Exists(_nav.Current);
        bool hasBitmap = _current?.First != null;

        var m = new MenuFlyout { Placement = PlacementMode.Pointer };
        m.Opened += (_, _) => _menuOpen = true;
        m.Closed += (_, _) => { _menuOpen = false; RestartFadeTimer(); };

        m.Items.Add(Mi(Loc.T("Nächstes Bild"), Symbol.ChevronRight, () => _ = NextAsync(), new KeyGesture(Key.Right), _nav.Count > 1));
        m.Items.Add(Mi(Loc.T("Vorheriges Bild"), Symbol.ChevronLeft, () => _ = PreviousAsync(), new KeyGesture(Key.Left), _nav.Count > 1));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Einpassen"), Symbol.ZoomFit, () => Surface.FitToWindow(), new KeyGesture(Key.D0), hasBitmap));
        m.Items.Add(Mi(Loc.T("100 %"), Symbol.ZoomIn, () => Surface.ActualSize(), new KeyGesture(Key.D1), hasBitmap));
        m.Items.Add(Mi(Loc.T("Nach rechts drehen"), Symbol.ArrowRotateClockwise, () => Surface.RotateBy(90), new KeyGesture(Key.R), hasBitmap));
        m.Items.Add(Mi(Loc.T("Nach links drehen"), Symbol.ArrowRotateCounterclockwise, () => Surface.RotateBy(-90), new KeyGesture(Key.R, KeyModifiers.Shift), hasBitmap));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Diashow starten"), Symbol.Play, () => ToggleSlideshow(), new KeyGesture(Key.Space), _nav.Count > 1));
        m.Items.Add(Mi(Loc.T("Bilder vergleichen …"), Symbol.LayoutColumnTwo, () => _ = OpenCompareAsync(), new KeyGesture(Key.C), _nav.Count > 1));
        m.Items.Add(Mi(Loc.T("Aussortieren"), Symbol.Delete, () => _ = CullCurrentAsync(), new KeyGesture(Key.Delete), hasFile));
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Bild kopieren"), Symbol.Copy, CopyImageToClipboard, new KeyGesture(Key.C, KeyModifiers.Control), hasBitmap));
        m.Items.Add(Mi(Loc.T("Im Explorer zeigen"), Symbol.Folder, ShowInExplorer, new KeyGesture(Key.L, KeyModifiers.Control), hasFile));
        if (EditorLocator.HasEditor)
        {
            var name = string.IsNullOrWhiteSpace(SettingsStore.Current.EditorName) ? "Editor" : SettingsStore.Current.EditorName;
            m.Items.Add(Mi(Loc.F("In {0} bearbeiten (Strg+E)", name), Symbol.Edit, () => OnOpenEditor(this, new RoutedEventArgs()), null, hasFile));
        }
        m.Items.Add(new Separator());
        m.Items.Add(Mi(Loc.T("Vollbild"), Symbol.FullScreenMaximize, () => FullscreenToggleRequested?.Invoke(), new KeyGesture(Key.F11)));
        m.Items.Add(Mi(Loc.T("Hilfe und Tastenkürzel …"), Symbol.QuestionCircle, () => ShowHelp(), new KeyGesture(Key.F1)));
        m.Items.Add(Mi(Loc.T("Menü …"), Symbol.MoreVertical, ShowMenu));

        m.ShowAt(Surface, showAtPointer: true);
    }

    /// <summary>Seitliche Maustasten blättern wie im Browser: zurück = vorheriges, vor = nächstes Bild.</summary>
    private async void OnViewerMouseDown(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsXButton1Pressed) { e.Handled = true; await PreviousAsync(); }
        else if (props.IsXButton2Pressed) { e.Handled = true; await NextAsync(); }
    }
}
