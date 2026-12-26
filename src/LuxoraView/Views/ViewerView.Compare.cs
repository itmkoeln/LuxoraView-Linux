using System.Windows;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    /// <summary>C: markierte Bilder (Strg+Klick auf Miniaturen) nebeneinander, sonst das aktuelle Bild mit seinen Nachbarn.</summary>
    private async Task OpenCompareAsync()
    {
        if (_nav.Count < 2) { ShowToast(Loc.T("Für den Vergleich werden mindestens zwei Bilder benötigt.")); return; }
        StopSlideshow();

        var marked = _items.Where(i => i.IsMarked).Select(i => i.Path).ToList();
        List<string> list;
        int start;
        if (marked.Count >= 2) { list = marked; start = 0; }
        else { list = _nav.Files.ToList(); start = Math.Max(0, _nav.Index); }

        var win = new Dialogs.CompareWindow(list, start) { Owner = Window.GetWindow(this) };
        win.ShowDialog();
        ClearMarks();

        var open = win.OpenPath;
        if (open != null)
        {
            int idx = _nav.Files.FindIndex(f => string.Equals(f, open, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) await GoToAsync(idx);
        }
    }

    private void ClearMarks()
    {
        foreach (var i in _items) i.IsMarked = false;
    }
}
