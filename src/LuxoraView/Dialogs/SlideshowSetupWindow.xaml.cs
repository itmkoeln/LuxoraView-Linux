using System.Globalization;
using System.Windows;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>Einrichtung vor dem Start der Diashow; schreibt die Auswahl in die Einstellungen.</summary>
public partial class SlideshowSetupWindow : Window
{
    private sealed record Choice(string Code, string Text) { public override string ToString() => Text; }
    private sealed record MonitorChoice(string Device, string Text) { public override string ToString() => Text; }

    public SlideshowSetupWindow()
    {
        InitializeComponent();
        Loc.Apply(this);
        var s = SettingsStore.Current;

        CmbMonitor.Items.Add(new MonitorChoice("", Loc.T("Bildschirm dieses Fensters")));
        foreach (var m in MonitorHelper.All()) CmbMonitor.Items.Add(new MonitorChoice(m.Device, m.ToString()));
        CmbMonitor.SelectedItem = CmbMonitor.Items.Cast<MonitorChoice>()
            .FirstOrDefault(c => string.Equals(c.Device, s.SlideshowMonitor, StringComparison.OrdinalIgnoreCase)) ?? CmbMonitor.Items[0];

        foreach (var (code, text) in SlideshowWindow.Transitions) CmbTransition.Items.Add(new Choice(code, Loc.T(text)));
        CmbTransition.SelectedItem = CmbTransition.Items.Cast<Choice>().FirstOrDefault(c => c.Code == s.SlideshowTransition) ?? CmbTransition.Items[0];

        TxtSeconds.Text = s.SlideshowSeconds.ToString("0.#", CultureInfo.CurrentCulture);
        ChkShuffle.IsChecked = s.SlideshowShuffle;
        ChkLoop.IsChecked = s.SlideshowLoop;
        ChkName.IsChecked = s.SlideshowShowName;
        ChkDate.IsChecked = s.SlideshowShowDate;
        ChkCamera.IsChecked = s.SlideshowShowCamera;
        ChkCounter.IsChecked = s.SlideshowShowCounter;
        ChkNoAsk.IsChecked = !s.SlideshowAsk;
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        var s = SettingsStore.Current;
        if (double.TryParse(TxtSeconds.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
            s.SlideshowSeconds = Math.Clamp(sec, 1, 600);
        s.SlideshowMonitor = (CmbMonitor.SelectedItem as MonitorChoice)?.Device ?? "";
        s.SlideshowTransition = (CmbTransition.SelectedItem as Choice)?.Code ?? "fade";
        s.SlideshowShuffle = ChkShuffle.IsChecked == true;
        s.SlideshowLoop = ChkLoop.IsChecked == true;
        s.SlideshowShowName = ChkName.IsChecked == true;
        s.SlideshowShowDate = ChkDate.IsChecked == true;
        s.SlideshowShowCamera = ChkCamera.IsChecked == true;
        s.SlideshowShowCounter = ChkCounter.IsChecked == true;
        s.SlideshowAsk = ChkNoAsk.IsChecked != true;
        SettingsStore.Save();
        DialogResult = true;
    }
}
