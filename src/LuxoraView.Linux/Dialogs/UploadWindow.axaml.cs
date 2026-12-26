using Avalonia.Controls;
using Avalonia.Interactivity;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public sealed class TargetVm
{
    public TargetVm(UploadTarget t, bool isDefault) { Target = t; IsDefault = isDefault; }
    public UploadTarget Target { get; }
    public bool IsDefault { get; }
    public string Name => Target.Name + (IsDefault ? Loc.T("  ★ Standard") : "");
    public string Summary => Target.Kind switch
    {
        UploadKind.Folder => Loc.T("Ordner: ") + Target.Location,
        UploadKind.WebDav => "WebDAV: " + Target.Location,
        UploadKind.Ftps => $"FTPS: {Target.User}@{Target.Location}{Target.RemoteDir}",
        _ => $"SFTP: {Target.User}@{Target.Location}{Target.RemoteDir}"
    };
}

public partial class UploadWindow : Window
{
    private readonly string _file;
    private CancellationTokenSource? _cts;

    public UploadWindow() : this("") { }

    public UploadWindow(string file)
    {
        InitializeComponent();
        Loc.Apply(this);
        _file = file;
        LblFile.Text = Path.GetFileName(file);
        Reload();
        Closed += (_, _) => _cts?.Cancel();
    }

    private void Reload()
    {
        var s = SettingsStore.Current;
        var sel = (Targets.SelectedItem as TargetVm)?.Target.Id ?? s.DefaultUploadTargetId;
        var list = s.UploadTargets.Select(t => new TargetVm(t, t.Id == s.DefaultUploadTargetId)).ToList();
        Targets.ItemsSource = list;
        Targets.SelectedItem = list.FirstOrDefault(v => v.Target.Id == sel) ?? list.FirstOrDefault();
    }

    private async void OnNew(object? sender, RoutedEventArgs e)
    {
        var t = new UploadTarget();
        var w = new TargetEditWindow(t);
        if (await w.ShowDialog<bool?>(this) == true)
        {
            SettingsStore.Current.UploadTargets.Add(t);
            if (string.IsNullOrEmpty(SettingsStore.Current.DefaultUploadTargetId))
                SettingsStore.Current.DefaultUploadTargetId = t.Id;
            SettingsStore.Save();
            Reload();
            if (Targets.ItemsSource is IEnumerable<TargetVm> items)
                Targets.SelectedItem = items.FirstOrDefault(v => v.Target.Id == t.Id);
        }
    }

    private async void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (Targets.SelectedItem is not TargetVm vm) return;
        var w = new TargetEditWindow(vm.Target);
        if (await w.ShowDialog<bool?>(this) == true)
        {
            SettingsStore.Save();
            Reload();
        }
    }

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (Targets.SelectedItem is not TargetVm vm) return;
        var answer = await Msg.ShowAsync(
            this,
            Loc.F("Ziel „{0}“ löschen?", vm.Target.Name),
            "LuxoraView",
            MsgButtons.YesNo,
            MsgIcon.Question);
        if (answer != MsgResult.Yes) return;

        SettingsStore.Current.UploadTargets.Remove(vm.Target);
        if (SettingsStore.Current.DefaultUploadTargetId == vm.Target.Id)
            SettingsStore.Current.DefaultUploadTargetId = "";
        SettingsStore.Save();
        Reload();
    }

    private void OnDefault(object? sender, RoutedEventArgs e)
    {
        if (Targets.SelectedItem is not TargetVm vm) return;
        SettingsStore.Current.DefaultUploadTargetId = vm.Target.Id;
        SettingsStore.Save();
        Reload();
    }

    private async void OnTransfer(object? sender, RoutedEventArgs e)
    {
        if (Targets.SelectedItem is not TargetVm vm)
        {
            LblStatus.Text = Loc.T("Bitte zuerst ein Ziel anlegen oder auswählen.");
            return;
        }
        BtnGo.IsEnabled = false;
        Progress.IsVisible = true;
        Progress.Value = 0;
        LblStatus.Text = Loc.F("Übertrage nach „{0}“ …", vm.Target.Name);
        _cts = new CancellationTokenSource();
        try
        {
            var prog = new Progress<double>(v => Progress.Value = v);
            await TransferService.UploadAsync(vm.Target, _file, prog, _cts.Token);
            Progress.Value = 1;
            LblStatus.Text = Loc.T("Fertig ✔");
        }
        catch (OperationCanceledException) { LblStatus.Text = Loc.T("Abgebrochen."); }
        catch (Exception ex) { LblStatus.Text = Loc.T("Fehler: ") + ex.Message; }
        finally { BtnGo.IsEnabled = true; }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
