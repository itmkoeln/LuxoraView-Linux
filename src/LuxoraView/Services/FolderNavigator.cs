using System.IO;

namespace LuxoraView.Services;

public sealed class FolderNavigator : IDisposable
{
    private FileSystemWatcher? _watcher;
    private System.Windows.Threading.DispatcherTimer? _debounce;

    public string? Directory { get; private set; }
    public List<string> Files { get; private set; } = new();
    public int Index { get; private set; } = -1;
    public bool UsedExplorerOrder { get; private set; }

    public string? Current => Index >= 0 && Index < Files.Count ? Files[Index] : null;
    public int Count => Files.Count;

    /// <summary>Wird ausgelöst, wenn sich die Dateiliste durch Änderungen im Ordner ändert (UI-Thread).</summary>
    public event Action? ListChanged;

    public void Open(string filePath)
    {
        filePath = Path.GetFullPath(filePath);
        Directory = Path.GetDirectoryName(filePath);
        Rebuild(filePath);
        StartWatcher();
    }

    private int _openGen;

    /// <summary>
    /// Öffnet die Datei sofort (Liste = nur diese Datei) und baut die Ordnerliste im Hintergrund auf; danach kommt <see cref="ListChanged"/>.
    /// So erscheint das erste Bild auch in Ordnern mit tausenden Dateien ohne Wartezeit.
    /// </summary>
    public async Task OpenAsync(string filePath)
    {
        filePath = Path.GetFullPath(filePath);
        int gen = ++_openGen;
        Directory = Path.GetDirectoryName(filePath);
        Files = new List<string> { filePath };
        Index = 0;
        UsedExplorerOrder = false;
        StartWatcher();

        var dir = Directory;
        var s = SettingsStore.Current;
        var mode = s.SortMode; var desc = s.SortDescending;
        List<string> list;
        try { list = await Task.Run(() => BuildList(dir!, filePath, mode, desc)); }
        catch { return; }
        if (gen != _openGen || !string.Equals(Directory, dir, StringComparison.OrdinalIgnoreCase)) return;

        // Explorer-Reihenfolge braucht den UI-Thread (COM)
        if (mode == SortMode.Explorer && dir != null) ApplyExplorerOrder(dir, list, out _, ref desc);
        Files = list;
        Index = Math.Max(0, list.FindIndex(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase)));
        ListChanged?.Invoke();
    }

    /// <summary>Dateien des Ordners, sortiert (im Explorer-Modus zunächst natürlich; die Explorer-Reihenfolge folgt auf dem UI-Thread).</summary>
    private static List<string> BuildList(string dir, string keep, SortMode mode, bool desc)
    {
        List<string> files;
        try { files = System.IO.Directory.EnumerateFiles(dir).Where(FormatCatalog.IsSupported).ToList(); }
        catch { files = new List<string>(); }
        if (!files.Contains(keep, StringComparer.OrdinalIgnoreCase) && File.Exists(keep)) files.Add(keep);

        if (mode == SortMode.Explorer)
        {
            files.Sort(Native.StrCmpLogicalW);
            if (desc) files.Reverse();
            return files;
        }
        return Sort(files, mode, desc);
    }

    private bool ApplyExplorerOrder(string dir, List<string> files, out bool used, ref bool desc)
    {
        used = false;
        var ex = ExplorerOrder.TryGetOrder(dir);
        if (ex == null) return false;
        var set = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        var ordered = ex.Where(set.Contains).ToList();
        var rest = files.Except(ordered, StringComparer.OrdinalIgnoreCase).OrderBy(f => f, Comparer<string>.Create(Native.StrCmpLogicalW));
        ordered.AddRange(rest);
        files.Clear();
        files.AddRange(ordered);
        UsedExplorerOrder = used = true;
        return true;
    }

    public void SetSort(SortMode mode, bool descending)
    {
        var cur = Current;
        SettingsStore.Current.SortMode = mode;
        SettingsStore.Current.SortDescending = descending;
        Rebuild(cur);
    }

    public void Refresh() => Rebuild(Current);

    private void Rebuild(string? keep)
    {
        if (Directory == null) return;
        var s = SettingsStore.Current;

        List<string> files;
        try
        {
            files = System.IO.Directory.EnumerateFiles(Directory)
                .Where(FormatCatalog.IsSupported).ToList();
        }
        catch { files = new List<string>(); }

        if (keep != null && !files.Contains(keep, StringComparer.OrdinalIgnoreCase) && File.Exists(keep))
            files.Add(keep);

        UsedExplorerOrder = false;
        if (s.SortMode == SortMode.Explorer)
        {
            var ex = ExplorerOrder.TryGetOrder(Directory);
            if (ex != null)
            {
                var set = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
                var ordered = ex.Where(set.Contains).ToList();
                var rest = files.Except(ordered, StringComparer.OrdinalIgnoreCase)
                                .OrderBy(f => f, Comparer<string>.Create(Native.StrCmpLogicalW));
                ordered.AddRange(rest);
                files = ordered;
                UsedExplorerOrder = true;
            }
            else
            {
                files.Sort(Native.StrCmpLogicalW);
                if (s.SortDescending) files.Reverse();
            }
        }
        else
        {
            files = Sort(files, s.SortMode, s.SortDescending);
        }

        Files = files;
        Index = keep == null ? (files.Count > 0 ? 0 : -1)
                             : files.FindIndex(f => string.Equals(f, keep, StringComparison.OrdinalIgnoreCase));
        if (Index < 0 && files.Count > 0) Index = 0;
    }

    private static List<string> Sort(List<string> files, SortMode mode, bool desc)
    {
        IOrderedEnumerable<string> q = mode switch
        {
            SortMode.Modified => files.OrderBy(f => SafeTime(f, false)),
            SortMode.Created  => files.OrderBy(f => SafeTime(f, true)),
            SortMode.Size     => files.OrderBy(f => SafeSize(f)),
            SortMode.Type     => files.OrderBy(f => Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)
                                      .ThenBy(f => f, Comparer<string>.Create(Native.StrCmpLogicalW)),
            _                 => files.OrderBy(f => Path.GetFileName(f), Comparer<string>.Create(Native.StrCmpLogicalW))
        };
        var list = q.ToList();
        if (desc) list.Reverse();
        return list;
    }

    private static DateTime SafeTime(string f, bool created)
    {
        try { return created ? File.GetCreationTimeUtc(f) : File.GetLastWriteTimeUtc(f); } catch { return DateTime.MinValue; }
    }
    private static long SafeSize(string f)
    {
        try { return new FileInfo(f).Length; } catch { return 0; }
    }

    public string? Next(bool wrap = true)
    {
        if (Files.Count == 0) return null;
        if (Index + 1 < Files.Count) Index++;
        else if (wrap) Index = 0;
        else return null;
        return Current;
    }

    public string? Previous(bool wrap = true)
    {
        if (Files.Count == 0) return null;
        if (Index - 1 >= 0) Index--;
        else if (wrap) Index = Files.Count - 1;
        else return null;
        return Current;
    }

    /// <summary>
    /// Nimmt die verschobenen Dateien (die aktuelle und ggf. ihr RAW/JPG-Partner) aus der Liste und stellt auf die nächste Datei.
    /// Am Ende der Liste bleibt die letzte stehen.
    /// </summary>
    public string? RemoveFiles(ISet<string> moved)
    {
        if (Index < 0 || Index >= Files.Count) return Current;
        int before = 0;
        for (int i = 0; i < Index; i++) if (moved.Contains(Files[i])) before++;
        Files.RemoveAll(moved.Contains);
        Index = Math.Min(Index - before, Files.Count - 1);
        return Current;
    }

    public void Reinsert(string path)
    {
        if (Directory == null) return;
        Rebuild(path);
    }

    public string? First() { if (Files.Count == 0) return null; Index = 0; return Current; }
    public string? Last() { if (Files.Count == 0) return null; Index = Files.Count - 1; return Current; }

    public string? GoTo(int index)
    {
        if (index < 0 || index >= Files.Count) return null;
        Index = index;
        return Current;
    }

    public string? PeekNeighbor(int delta)
    {
        if (Files.Count == 0) return null;
        int i = ((Index + delta) % Files.Count + Files.Count) % Files.Count;
        return Files[i];
    }

    private void StartWatcher()
    {
        _watcher?.Dispose();
        if (Directory == null) return;
        try
        {
            _watcher = new FileSystemWatcher(Directory) { EnableRaisingEvents = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            _watcher.Created += (_, _) => Kick();
            _watcher.Deleted += (_, _) => Kick();
            _watcher.Renamed += (_, _) => Kick();
        }
        catch { }

        _debounce ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _debounce.Tick -= OnDebounce;
        _debounce.Tick += OnDebounce;
    }

    private void Kick()
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() => { _debounce?.Stop(); _debounce?.Start(); });
    }

    private void OnDebounce(object? sender, EventArgs e)
    {
        _debounce?.Stop();
        var cur = Current;
        Rebuild(cur);
        ListChanged?.Invoke();
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Stop();
    }
}
