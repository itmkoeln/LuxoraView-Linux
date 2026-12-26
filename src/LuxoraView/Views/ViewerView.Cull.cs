using System.IO;
using System.Windows;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    private readonly Stack<List<CullService.Move>> _cullUndo = new();
    private bool _culling;

    private bool InCullFolder => CullService.IsCullFolder(_nav.Directory);

    /// <summary>Nimmt die verschobenen Dateien aus Liste und Vorschauleiste (gezielt, kein Neuaufbau aller Miniaturen).</summary>
    private void RemoveFromList(IEnumerable<string> paths)
    {
        var set = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        _nav.RemoveFiles(set);
        _suppressSel = true;
        for (int i = _items.Count - 1; i >= 0; i--)
            if (set.Contains(_items[i].Path)) _items.RemoveAt(i);
        _suppressSel = false;
        SyncFilmstripSelection();
    }

    /// <summary>Entf: Bild samt RAW/JPG-Partner und Sidecars nach „_aussortiert“, dann weiter zum nächsten Bild.</summary>
    private async Task CullCurrentAsync()
    {
        if (_culling || RedactPanel.Visibility == Visibility.Visible) return;
        var path = _nav.Current;
        if (path == null || !File.Exists(path)) return;
        if (InCullFolder)
        {
            ShowToast(Loc.T("Im Ordner „_aussortiert“: Zurückholen über das Menü (oder Strg+Z nach dem Aussortieren)."));
            return;
        }

        _culling = true;
        try
        {
            StopSlideshow();
            List<CullService.Move> moves;
            try { moves = await Task.Run(() => CullService.MoveAside(path)); }
            catch (CullService.CullException ex) { ShowToast(ex.Message); return; }

            _cullUndo.Push(moves);
            RemoveFromList(moves.Select(m => m.From));
            await ShowCurrentAsync();
            int n = moves.Count;
            ShowToast(n > 1
                ? Loc.F("Aussortiert ({0} Dateien) – Strg+Z macht es rückgängig", n)
                : Loc.T("Aussortiert – Strg+Z macht es rückgängig"));
        }
        finally { _culling = false; }
    }

    /// <summary>Strg+Z: letztes Aussortieren zurücknehmen und das Bild wieder anzeigen.</summary>
    private async Task UndoCullAsync()
    {
        if (_culling) return;
        if (_cullUndo.Count == 0) { ShowToast(Loc.T("Nichts rückgängig zu machen.")); return; }
        _culling = true;
        try
        {
            var moves = _cullUndo.Pop();
            int failed = await Task.Run(() => CullService.Undo(moves));
            var first = moves[0].From;
            if (failed > 0) ShowToast(Loc.T("Nicht alles konnte zurückgeholt werden (Zieldatei existiert schon oder fehlt)."));
            else ShowToast(Loc.T("Zurückgeholt"));

            if (File.Exists(first) && string.Equals(Path.GetDirectoryName(first), _nav.Directory, StringComparison.OrdinalIgnoreCase))
            {
                _nav.Reinsert(first);
                RebuildFilmstrip();
                await ShowCurrentAsync();
            }
        }
        finally { _culling = false; }
    }

    /// <summary>Menü: Bilder aus „_aussortiert“ ansehen.</summary>
    private async void ShowCulled()
    {
        var dir = _nav.Directory;
        if (dir == null) return;
        var folder = Path.Combine(dir, CullService.FolderName);
        if (!Directory.Exists(folder) || !Directory.EnumerateFiles(folder).Any(FormatCatalog.IsSupported))
        {
            ShowToast(Loc.T("Noch nichts aussortiert."));
            return;
        }
        await OpenPathAsync(folder);
    }

    /// <summary>Menü (nur in „_aussortiert“): aktuelles Bild mit Partnern in den Ordner darüber zurückholen.</summary>
    private async void RestoreCurrent()
    {
        var path = _nav.Current;
        if (path == null || !InCullFolder || _culling) return;
        _culling = true;
        try
        {
            List<CullService.Move> moves;
            try { moves = await Task.Run(() => CullService.Restore(path)); }
            catch (CullService.CullException ex) { ShowToast(ex.Message); return; }
            RemoveFromList(moves.Select(m => m.From));
            await ShowCurrentAsync();
            ShowToast(Loc.T("Zurückgeholt"));
        }
        finally { _culling = false; }
    }
}
