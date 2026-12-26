using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>Einrichtung vor dem Start der Diashow; schreibt die Auswahl in die Einstellungen.</summary>
public partial class SlideshowSetupWindow : Window
{
    private sealed record Choice(string Code, string Text) { public override string ToString() => Text; }
    private sealed record MonitorChoice(string Id, string Text) { public override string ToString() => Text; }

    public SlideshowSetupWindow()
    {
        InitializeComponent();
        Loc.Apply(this);
        var s = SettingsStore.Current;

        PopulateMonitors(s.SlideshowMonitor);

        foreach (var (code, text) in SlideshowWindow.Transitions)
            CmbTransition.Items.Add(new Choice(code, Loc.T(text)));
        CmbTransition.SelectedItem = CmbTransition.Items.OfType<Choice>()
            .FirstOrDefault(c => c.Code == s.SlideshowTransition) ?? CmbTransition.Items[0];

        TxtSeconds.Text = s.SlideshowSeconds.ToString("0.#", CultureInfo.CurrentCulture);
        ChkShuffle.IsChecked = s.SlideshowShuffle;
        ChkLoop.IsChecked = s.SlideshowLoop;
        ChkName.IsChecked = s.SlideshowShowName;
        ChkDate.IsChecked = s.SlideshowShowDate;
        ChkCamera.IsChecked = s.SlideshowShowCamera;
        ChkCounter.IsChecked = s.SlideshowShowCounter;
        ChkNoAsk.IsChecked = !s.SlideshowAsk;

        Opened += (_, _) =>
        {
            if (CmbMonitor.Items.Count <= 1)
                PopulateMonitors(SettingsStore.Current.SlideshowMonitor);
        };
    }

    private void PopulateMonitors(string selectedId)
    {
        CmbMonitor.Items.Clear();
        CmbMonitor.Items.Add(new MonitorChoice("", Loc.T("Bildschirm dieses Fensters")));
        int idx = 1;
        try
        {
            foreach (var screen in Screens.All)
            {
                var id = SlideshowWindow.ScreenId(screen, idx);
                var label = SlideshowWindow.ScreenLabel(screen, idx);
                CmbMonitor.Items.Add(new MonitorChoice(id, label));
                idx++;
            }
        }
        catch { }

        CmbMonitor.SelectedItem = CmbMonitor.Items.OfType<MonitorChoice>()
            .FirstOrDefault(c => string.Equals(c.Id, selectedId, StringComparison.OrdinalIgnoreCase))
            ?? CmbMonitor.Items[0];
    }

    private void OnStart(object? sender, RoutedEventArgs e)
    {
        var s = SettingsStore.Current;
        var text = (TxtSeconds.Text ?? "").Replace(',', '.');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
            s.SlideshowSeconds = Math.Clamp(sec, 1, 600);
        s.SlideshowMonitor = (CmbMonitor.SelectedItem as MonitorChoice)?.Id ?? "";
        s.SlideshowTransition = (CmbTransition.SelectedItem as Choice)?.Code ?? "fade";
        s.SlideshowShuffle = ChkShuffle.IsChecked == true;
        s.SlideshowLoop = ChkLoop.IsChecked == true;
        s.SlideshowShowName = ChkName.IsChecked == true;
        s.SlideshowShowDate = ChkDate.IsChecked == true;
        s.SlideshowShowCamera = ChkCamera.IsChecked == true;
        s.SlideshowShowCounter = ChkCounter.IsChecked == true;
        s.SlideshowAsk = ChkNoAsk.IsChecked != true;
        SettingsStore.Save();
        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
