using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using LuxoraView.Platform;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public sealed class AssocRow : INotifyPropertyChanged
{
    private bool _selected;
    public string Ext { get; init; } = "";
    public string Label { get; init; } = "";
    public string Current { get; set; } = "";
    public IBrush CurrentBrush { get; set; } = Brushes.Gray;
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
    private static readonly IBrush AccentHiBrush = new SolidColorBrush(Color.Parse("#FF7BA2FF"));
    private static readonly IBrush TextNormalBrush = new SolidColorBrush(Color.Parse("#FFECEEF4"));

    private List<AssocRow> _rows = new();
    private readonly string? _gnomeControlCenter;

    public AssociationsWindow()
    {
        InitializeComponent();
        Loc.Apply(this);

        _gnomeControlCenter = PlatformPaths.Which("gnome-control-center");
        BtnOpenSettings.IsVisible = _gnomeControlCenter != null;

        Reload();
    }

    private void Reload()
    {
        var selected = _rows.Where(r => r.Selected).Select(r => r.Ext).ToHashSet();
        _rows = FormatCatalog.Formats
            .Where(f => f.Ext != "jpe" && f.InAssociations)
            .Select(f =>
            {
                bool mine = FileAssociationService.IsDefault(f.Ext);
                return new AssocRow
                {
                    Ext = f.Ext,
                    Label = $".{f.Ext}   {f.DisplayName}",
                    Current = FileAssociationService.DescribeCurrent(f.Ext) + (mine ? "  ✔" : ""),
                    CurrentBrush = mine ? AccentHiBrush : TextNormalBrush,
                    Hint = FileAssociationService.PreviewHint(f.Ext),
                    Selected = selected.Contains(f.Ext)
                };
            }).ToList();
        Rows.ItemsSource = _rows;
    }

    private IEnumerable<string> Selected => _rows.Where(r => r.Selected).Select(r => r.Ext);

    private void OnSelectAll(object? sender, RoutedEventArgs e) { foreach (var r in _rows) r.Selected = true; }
    private void OnSelectNone(object? sender, RoutedEventArgs e) { foreach (var r in _rows) r.Selected = false; }
    private void OnSelectOthers(object? sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.Selected = !FileAssociationService.IsDefault(r.Ext);
    }

    private void OnRegister(object? sender, RoutedEventArgs e)
    {
        var list = Selected.ToList();
        if (list.Count == 0) { LblStatus.Text = Loc.T("Bitte mindestens ein Format auswählen."); return; }
        try
        {
            FileAssociationService.Register(list);
            Reload();
            LblStatus.Text = Loc.F("{0} Format(e) als Standard für LuxoraView festgelegt (xdg-mime).", list.Count);
        }
        catch (Exception ex) { LblStatus.Text = Loc.T("Fehler: ") + ex.Message; }
    }

    private void OnUnregister(object? sender, RoutedEventArgs e)
    {
        var list = Selected.ToList();
        if (list.Count == 0) { LblStatus.Text = Loc.T("Bitte mindestens ein Format auswählen."); return; }
        try
        {
            FileAssociationService.Unregister(list);
            Reload();
            LblStatus.Text = Loc.T("Registrierung für die ausgewählten Formate entfernt.");
        }
        catch (Exception ex) { LblStatus.Text = Loc.T("Fehler: ") + ex.Message; }
    }

    private void OnOpenSettings(object? sender, RoutedEventArgs e)
    {
        if (_gnomeControlCenter != null)
            Proc.Start(_gnomeControlCenter, "default-apps");
        else
            FileAssociationService.OpenDefaultAppsSettings();
    }

    private void OnOpenWith(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Tag: string ext }) return;
        try
        {
            FileAssociationService.Register(new[] { ext });
            Reload();
            LblStatus.Text = Loc.F(".{0} als Standard für LuxoraView festgelegt.", ext);
        }
        catch (Exception ex) { LblStatus.Text = Loc.T("Fehler: ") + ex.Message; }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
