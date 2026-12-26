using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public sealed class AssocRow : INotifyPropertyChanged
{
    private bool _selected;
    public string Ext { get; init; } = "";
    public string Label { get; init; } = "";
    public string Current { get; set; } = "";
    public Brush CurrentBrush { get; set; } = Brushes.Gray;
    public string Hint { get; init; } = "";
    public bool Selected
    {
        get => _selected;
        set { _selected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class AssociationsWindow : Window
{
    private List<AssocRow> _rows = new();

    public AssociationsWindow()
    {
        InitializeComponent();
        Loc.Apply(this);
        Reload();
    }

    private void Reload()
    {
        var selected = _rows.Where(r => r.Selected).Select(r => r.Ext).ToHashSet();
        _rows = FormatCatalog.Formats
            .Where(f => f.Ext != "jpe" && f.InAssociations)      // Duplikate, die in der Praxis selten vorkommen, nicht anbieten
            .Select(f =>
            {
                bool mine = FileAssociationService.IsDefault(f.Ext);
                return new AssocRow
                {
                    Ext = f.Ext,
                    Label = $".{f.Ext}   {f.DisplayName}",
                    Current = FileAssociationService.DescribeCurrent(f.Ext) + (mine ? "  ✔" : ""),
                    CurrentBrush = mine ? (Brush)FindResource("AccentHiBrush") : (Brush)FindResource("TextBrush"),
                    Hint = FileAssociationService.PreviewHint(f.Ext),
                    Selected = selected.Contains(f.Ext)
                };
            }).ToList();
        Rows.ItemsSource = _rows;
    }

    private IEnumerable<string> Selected => _rows.Where(r => r.Selected).Select(r => r.Ext);

    private void OnSelectAll(object sender, RoutedEventArgs e) { foreach (var r in _rows) r.Selected = true; }
    private void OnSelectNone(object sender, RoutedEventArgs e) { foreach (var r in _rows) r.Selected = false; }
    private void OnSelectOthers(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.Selected = !FileAssociationService.IsDefault(r.Ext);
    }

    private void OnRegister(object sender, RoutedEventArgs e)
    {
        var list = Selected.ToList();
        if (list.Count == 0) { LblStatus.Text = Loc.T("Bitte mindestens ein Format auswählen."); return; }
        try
        {
            FileAssociationService.Register(list);
            Reload();
            LblStatus.Text = Loc.F("{0} Format(e) registriert. Windows-Einstellungen werden geöffnet – dort „LuxoraView“ als Standard für die gewünschten Typen wählen.", list.Count);
            FileAssociationService.OpenDefaultAppsSettings();
        }
        catch (Exception ex) { LblStatus.Text = Loc.T("Fehler: ") + ex.Message; }
    }

    private void OnUnregister(object sender, RoutedEventArgs e)
    {
        var list = Selected.ToList();
        if (list.Count == 0) { LblStatus.Text = Loc.T("Bitte mindestens ein Format auswählen."); return; }
        FileAssociationService.Unregister(list);
        Reload();
        LblStatus.Text = Loc.T("Registrierung entfernt. Wurde LuxoraView als Standard genutzt, fällt Windows auf das vorherige Programm zurück.");
    }

    private void OnThumbs(object sender, RoutedEventArgs e)
    {
        bool installed = FileAssociationService.ThumbsProviderInstalled();
        var ask = MessageBox.Show(this,
            installed
                ? Loc.T("Der Miniatur-Provider ist bereits installiert.\n\nJa = neu registrieren / aktualisieren\nNein = entfernen")
                : Loc.T("Installiert den LuxoraView-Miniatur-Provider (COM-Komponente), damit der Explorer Vorschaubilder für PSD, RAW, Affinity und EPS zeigt.\n\nDafür wird einmalig eine Administrator-Bestätigung (UAC) benötigt. Fortfahren?"),
            Loc.T("Explorer-Miniaturen"), installed ? MessageBoxButton.YesNoCancel : MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask == MessageBoxResult.Cancel) return;
        bool install = installed ? ask == MessageBoxResult.Yes : ask == MessageBoxResult.Yes;
        if (!installed && ask == MessageBoxResult.No) return;
        var err = FileAssociationService.InstallThumbsProvider(install);
        if (err == null) FileAssociationService.SetThumbsHandlers(install);
        MessageBox.Show(this, err ?? (install ? Loc.T("Miniatur-Provider installiert. Ggf. Explorer neu starten bzw. den Miniatur-Cache leeren, damit alte Symbole ersetzt werden.") : Loc.T("Miniatur-Provider entfernt.")),
            Loc.T("Explorer-Miniaturen"), MessageBoxButton.OK, err == null ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e) => FileAssociationService.OpenDefaultAppsSettings();

    private void OnOpenWith(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not string ext) return;
        try
        {
            FileAssociationService.Register(new[] { ext });
            FileAssociationService.OpenWithDialog(ext);
            LblStatus.Text = Loc.F("„Öffnen mit“-Dialog für .{0}: LuxoraView wählen und „Immer diese App verwenden“ bestätigen.", ext);
        }
        catch (Exception ex) { LblStatus.Text = Loc.T("Fehler: ") + ex.Message; }
    }
}
