using Avalonia.Controls;
using Avalonia.Interactivity;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public sealed class MetaRow
{
    public MetaRow(MetaEntry e) { Group = e.Group; Name = e.Name; Value = e.Value; Marker = e.Sensitive ? "●" : ""; }
    public string Group { get; }
    public string Name { get; }
    public string Value { get; }
    public string Marker { get; }
}

public partial class MetadataWindow : Window
{
    private readonly string _path;

    /// <summary>true, wenn das Original überschrieben wurde (Viewer lädt dann neu).</summary>
    public bool FileChanged { get; private set; }

    public MetadataWindow() : this("") { }

    public MetadataWindow(string path)
    {
        InitializeComponent();
        Loc.Apply(this);
        _path = path;
        LblFile.Text = Path.GetFileName(path);

        if (!MetadataStripper.IsSupported(path))
        {
            LblSummary.Text = Loc.T("Für dieses Format wird das Entfernen von Metadaten nicht unterstützt (unterstützt: JPEG, PNG, TIFF, WebP, AVIF, HEIC, JXL, BMP, GIF).");
            BtnStrip.IsEnabled = false;
            return;
        }

        var entries = MetadataStripper.Inspect(path);
        List.ItemsSource = entries.Select(e => new MetaRow(e)).ToList();
        int sensitive = entries.Count(e => e.Sensitive);
        bool gps = entries.Any(e => e.Group.StartsWith("Standort", StringComparison.Ordinal));
        LblSummary.Text = entries.Count == 0
            ? Loc.T("Es wurden keine Metadaten gefunden (oder sie konnten nicht gelesen werden).")
            : Loc.F("{0} Einträge gefunden, davon {1} potenziell persönlich (●)", entries.Count, sensitive)
              + (gps ? Loc.T(" – enthält GPS-Standort!") : ".");
    }

    private async void OnStrip(object? sender, RoutedEventArgs e)
    {
        bool overwrite = RbOverwrite.IsChecked == true;
        if (overwrite)
        {
            var answer = await Msg.ShowAsync(
                this,
                Loc.T("Das Original wird dauerhaft verändert. Fortfahren?"),
                Loc.T("Metadaten entfernen"),
                MsgButtons.YesNo,
                MsgIcon.Warning);
            if (answer != MsgResult.Yes) return;
        }

        BtnStrip.IsEnabled = false;
        LblStatus.Text = Loc.T("Bearbeite …");
        try
        {
            var opt = new StripOptions
            {
                Mode = RbAll.IsChecked == true ? StripMode.All : StripMode.PersonalOnly,
                KeepColorProfile = ChkIcc.IsChecked == true,
                KeepOrientation = ChkOri.IsChecked == true,
                Overwrite = overwrite
            };
            var result = await MetadataStripper.StripAsync(_path, opt);
            FileChanged = overwrite;
            LblStatus.Text = Loc.T("Gespeichert: ") + result;
            if (!overwrite) BtnStrip.IsEnabled = true;
        }
        catch (Exception ex)
        {
            LblStatus.Text = Loc.T("Fehler: ") + ex.Message;
            BtnStrip.IsEnabled = true;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
