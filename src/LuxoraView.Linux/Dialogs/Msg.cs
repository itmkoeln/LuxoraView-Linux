using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

public enum MsgButtons { Ok, OkCancel, YesNo, YesNoCancel }
public enum MsgIcon { None, Info, Question, Warning, Error }
public enum MsgResult { None, Ok, Cancel, Yes, No }

/// <summary>
/// Ersatz für WPF MessageBox. Avalonia-Dialoge sind asynchron: <c>await Msg.ShowAsync(...)</c>.
/// Aus Hintergrund-Threads: <see cref="ShowBlocking"/> (blockiert den aufrufenden Thread, nie den UI-Thread aufrufen).
/// </summary>
public static class Msg
{
    public static Window? MainWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public static Task<MsgResult> ShowAsync(string text, string? title = null, MsgButtons buttons = MsgButtons.Ok, MsgIcon icon = MsgIcon.Info) =>
        ShowAsync(null, text, title, buttons, icon);

    public static async Task<MsgResult> ShowAsync(Window? owner, string text, string? title = null, MsgButtons buttons = MsgButtons.Ok, MsgIcon icon = MsgIcon.Info)
    {
        owner ??= ActiveWindow();
        var result = MsgResult.None;
        var win = new Window
        {
            Title = title ?? "LuxoraView",
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 340,
            MaxWidth = 640,
            CanResize = false,
            ShowInTaskbar = owner == null,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };

        var glyph = icon switch
        {
            MsgIcon.Info => "ℹ",
            MsgIcon.Question => "?",
            MsgIcon.Warning => "⚠",
            MsgIcon.Error => "✖",
            _ => ""
        };
        var color = icon switch
        {
            MsgIcon.Warning => Color.Parse("#F2B33D"),
            MsgIcon.Error => Color.Parse("#E5534B"),
            _ => Color.Parse("#4CA3FF")
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(20, 20, 20, 8) };
        if (glyph.Length > 0)
            row.Children.Add(new TextBlock { Text = glyph, FontSize = 26, Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Top });
        row.Children.Add(new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 540, VerticalAlignment = VerticalAlignment.Center });

        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(20, 8, 20, 18) };
        void Add(string label, MsgResult r, bool isDefault = false, bool isCancel = false)
        {
            var b = new Button { Content = Loc.T(label), MinWidth = 88, IsDefault = isDefault, IsCancel = isCancel, HorizontalContentAlignment = HorizontalAlignment.Center };
            b.Click += (_, _) => { result = r; win.Close(); };
            btns.Children.Add(b);
        }
        switch (buttons)
        {
            case MsgButtons.Ok: Add("OK", MsgResult.Ok, true, true); break;
            case MsgButtons.OkCancel: Add("OK", MsgResult.Ok, true); Add("Abbrechen", MsgResult.Cancel, false, true); break;
            case MsgButtons.YesNo: Add("Ja", MsgResult.Yes, true); Add("Nein", MsgResult.No, false, true); break;
            case MsgButtons.YesNoCancel: Add("Ja", MsgResult.Yes, true); Add("Nein", MsgResult.No); Add("Abbrechen", MsgResult.Cancel, false, true); break;
        }

        var root = new DockPanel();
        DockPanel.SetDock(btns, Dock.Bottom);
        root.Children.Add(btns);
        root.Children.Add(row);
        win.Content = root;

        if (owner != null && owner.IsVisible) await win.ShowDialog(owner);
        else
        {
            var tcs = new TaskCompletionSource();
            win.Closed += (_, _) => tcs.TrySetResult();
            win.Show();
            await tcs.Task;
        }
        if (result == MsgResult.None)
            result = buttons switch { MsgButtons.YesNo => MsgResult.No, MsgButtons.Ok => MsgResult.Ok, _ => MsgResult.Cancel };
        return result;
    }

    /// <summary>Für Hintergrund-Threads (z. B. SFTP-Hostkey-Rückfrage): wartet auf die Antwort im UI-Thread.</summary>
    public static MsgResult ShowBlocking(string text, string? title = null, MsgButtons buttons = MsgButtons.Ok, MsgIcon icon = MsgIcon.Info)
    {
        if (Dispatcher.UIThread.CheckAccess())
            throw new InvalidOperationException("ShowBlocking darf nicht im UI-Thread aufgerufen werden – ShowAsync verwenden.");
        return Dispatcher.UIThread.InvokeAsync(() => ShowAsync(text, title, buttons, icon)).GetAwaiter().GetResult();
    }

    public static Window? ActiveWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
            return d.Windows.FirstOrDefault(w => w.IsActive) ?? d.MainWindow;
        return null;
    }
}
