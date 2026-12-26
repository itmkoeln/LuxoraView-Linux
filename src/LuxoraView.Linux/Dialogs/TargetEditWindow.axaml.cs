using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public partial class TargetEditWindow : Window
{
    public UploadTarget Target { get; }

    public TargetEditWindow() : this(new UploadTarget()) { }

    public TargetEditWindow(UploadTarget target)
    {
        InitializeComponent();
        Loc.Apply(this);
        Target = target;

        TxtName.Text = target.Name;
        CmbKind.SelectedIndex = (int)target.Kind;
        TxtLocation.Text = target.Location;
        TxtRemoteDir.Text = string.IsNullOrEmpty(target.RemoteDir) ? "/" : target.RemoteDir;
        TxtPort.Text = target.Port.ToString();
        TxtUser.Text = target.User;
        PwdBox.Text = target.Password;
        TxtKey.Text = target.KeyFile;
        ChkImplicit.IsChecked = target.ImplicitFtps;
        ChkCert.IsChecked = target.AcceptAnyCertificate;
        ChkOverwrite.IsChecked = target.Overwrite;
        UpdateKindVisibility();
    }

    private UploadKind SelectedKind => (UploadKind)Math.Max(0, CmbKind.SelectedIndex);

    private void OnKindChanged(object? sender, SelectionChangedEventArgs e) => UpdateKindVisibility();

    private void UpdateKindVisibility()
    {
        if (PnlRemote == null) return;
        var k = SelectedKind;
        PnlRemote.IsVisible = k != UploadKind.Folder;
        BtnBrowse.IsVisible = k == UploadKind.Folder;
        PnlKey.IsVisible = k == UploadKind.Sftp;
        ChkImplicit.IsVisible = k == UploadKind.Ftps;
        ChkCert.IsVisible = k is UploadKind.WebDav or UploadKind.Ftps;
        PnlPort.IsVisible = k is UploadKind.Ftps or UploadKind.Sftp;
        LblLocation.Text = k switch
        {
            UploadKind.Folder => Loc.T("Ordner (z. B. /home/benutzer/Sync/Fotos oder gemountete Freigabe)"),
            UploadKind.WebDav => Loc.T("WebDAV-URL (z. B. https://cloud.example.de/remote.php/dav/files/benutzer)"),
            _ => Loc.T("Server (Hostname oder IP)")
        };
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Loc.T("Zielordner wählen"),
            AllowMultiple = false
        });
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) TxtLocation.Text = path;
    }

    private async void OnBrowseKey(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("SSH-Schlüsseldatei wählen"),
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType(Loc.T("Alle Dateien")) { Patterns = new[] { "*" } }
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) TxtKey.Text = path;
    }

    private void Apply(UploadTarget t)
    {
        t.Name = string.IsNullOrWhiteSpace(TxtName.Text) ? "Ziel" : TxtName.Text.Trim();
        t.Kind = SelectedKind;
        t.Location = (TxtLocation.Text ?? "").Trim();
        t.RemoteDir = (TxtRemoteDir.Text ?? "").Trim();
        t.Port = int.TryParse(TxtPort.Text, out var p) ? p : 0;
        t.User = (TxtUser.Text ?? "").Trim();
        t.Password = PwdBox.Text ?? "";
        t.KeyFile = (TxtKey.Text ?? "").Trim();
        t.ImplicitFtps = ChkImplicit.IsChecked == true;
        t.AcceptAnyCertificate = ChkCert.IsChecked == true;
        t.Overwrite = ChkOverwrite.IsChecked == true;
    }

    private async void OnTest(object? sender, RoutedEventArgs e)
    {
        var tmp = new UploadTarget();
        Apply(tmp);
        LblTest.Text = Loc.T("Teste …");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        LblTest.Text = await TransferService.TestAsync(tmp, cts.Token);
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtLocation.Text))
        {
            LblTest.Text = Loc.T("Bitte Ziel (Ordner/URL/Server) angeben.");
            return;
        }
        Apply(Target);
        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
