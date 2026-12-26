using System.Windows;
using System.Windows.Controls;
using LuxoraView.Services;
using Microsoft.Win32;

namespace LuxoraView.Dialogs;

public partial class TargetEditWindow : Window
{
    public UploadTarget Target { get; }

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
        PwdBox.Password = target.Password;
        TxtKey.Text = target.KeyFile;
        ChkImplicit.IsChecked = target.ImplicitFtps;
        ChkCert.IsChecked = target.AcceptAnyCertificate;
        ChkOverwrite.IsChecked = target.Overwrite;
        OnKindChanged(null!, null!);
    }

    private UploadKind SelectedKind => (UploadKind)Math.Max(0, CmbKind.SelectedIndex);

    private void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PnlRemote == null) return;
        var k = SelectedKind;
        PnlRemote.Visibility = k == UploadKind.Folder ? Visibility.Collapsed : Visibility.Visible;
        BtnBrowse.Visibility = k == UploadKind.Folder ? Visibility.Visible : Visibility.Collapsed;
        PnlKey.Visibility = k == UploadKind.Sftp ? Visibility.Visible : Visibility.Collapsed;
        ChkImplicit.Visibility = k == UploadKind.Ftps ? Visibility.Visible : Visibility.Collapsed;
        ChkCert.Visibility = k is UploadKind.WebDav or UploadKind.Ftps ? Visibility.Visible : Visibility.Collapsed;
        PnlPort.Visibility = k is UploadKind.Ftps or UploadKind.Sftp ? Visibility.Visible : Visibility.Collapsed;
        LblLocation.Text = k switch
        {
            UploadKind.Folder => Loc.T("Ordner (z. B. D:\\Sync\\Fotos oder \\\\server\\freigabe\\fotos)"),
            UploadKind.WebDav => Loc.T("WebDAV-URL (z. B. https://cloud.example.de/remote.php/dav/files/benutzer)"),
            _ => Loc.T("Server (Hostname oder IP)")
        };
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("Zielordner wählen") };
        if (dlg.ShowDialog(this) == true) TxtLocation.Text = dlg.FolderName;
    }

    private void OnBrowseKey(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Loc.T("SSH-Schlüsseldatei wählen"), Filter = Loc.T("Alle Dateien|*.*") };
        if (dlg.ShowDialog(this) == true) TxtKey.Text = dlg.FileName;
    }

    private void Apply(UploadTarget t)
    {
        t.Name = string.IsNullOrWhiteSpace(TxtName.Text) ? "Ziel" : TxtName.Text.Trim();
        t.Kind = SelectedKind;
        t.Location = TxtLocation.Text.Trim();
        t.RemoteDir = TxtRemoteDir.Text.Trim();
        t.Port = int.TryParse(TxtPort.Text, out var p) ? p : 0;
        t.User = TxtUser.Text.Trim();
        t.Password = PwdBox.Password;
        t.KeyFile = TxtKey.Text.Trim();
        t.ImplicitFtps = ChkImplicit.IsChecked == true;
        t.AcceptAnyCertificate = ChkCert.IsChecked == true;
        t.Overwrite = ChkOverwrite.IsChecked == true;
    }

    private async void OnTest(object sender, RoutedEventArgs e)
    {
        var tmp = new UploadTarget();
        Apply(tmp);
        LblTest.Text = Loc.T("Teste …");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        LblTest.Text = await TransferService.TestAsync(tmp, cts.Token);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtLocation.Text)) { LblTest.Text = Loc.T("Bitte Ziel (Ordner/URL/Server) angeben."); return; }
        Apply(Target);
        DialogResult = true;
    }
}
