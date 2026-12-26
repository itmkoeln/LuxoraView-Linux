using Avalonia.Threading;

namespace LuxoraView.Services;

public sealed class FolderNavigator : IDisposable
{
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _debounce;
    private int _openGen;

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
        _openGen++;
        Directory = Path.GetDirectoryName(filePath);
        Rebuild(filePath);
        StartWatcher();
    }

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
        if (dir == null) return;
        var s = SettingsStore.Current;
        var mode = s.SortMode;
        var desc = s.SortDescending;

        List<string> list;
        try { list = await Task.Run(() => BuildList(dir, filePath, mode, desc)); }
        catch { return; }

        if (gen != _openGen || !string.Equals(Directory, dir, PathComparison)) return;

        Files = list;
        Index = Math.Max(0, list.FindIndex(f => string.Equals(f, filePath, PathComparison)));
        ListChanged?.Invoke();
    }

    private static List<string> BuildList(string dir, string keep, SortMode mode, bool desc)
    {
        List<string> files;
        try { files = System.IO.Directory.EnumerateFiles(dir).Where(FormatCatalog.IsSupported).ToList(); }
        catch { files = new List<string>(); }

        if (!files.Contains(keep, PathComparer) && File.Exists(keep))
            files.Add(keep);

        // Unter Linux entspricht SortMode.Explorer der natürlichen Namenssortierung (wie Nautilus/Dolphin)
        var effectiveMode = mode == SortMode.Explorer ? SortMode.Name : mode;
        return Sort(files, effectiveMode, desc);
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

        if (keep != null && !files.Contains(keep, PathComparer) && File.Exists(keep))
            files.Add(keep);

        // Unter Linux entspricht SortMode.Explorer der natürlichen Namenssortierung (wie Nautilus/Dolphin)
        UsedExplorerOrder = false;
        var effectiveMode = s.SortMode == SortMode.Explorer ? SortMode.Name : s.SortMode;
        files = Sort(files, effectiveMode, s.SortDescending);

        Files = files;
        Index = keep == null ? (files.Count > 0 ? 0 : -1)
                             : files.FindIndex(f => string.Equals(f, keep, PathComparison));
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
                                      .ThenBy(f => Path.GetFileName(f), NaturalComparer.Instance),
            _                 => files.OrderBy(f => Path.GetFileName(f), NaturalComparer.Instance)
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
        Index = Files.Count == 0 ? -1 : Math.Clamp(Index - before, 0, Files.Count - 1);
        return Current;
    }

    /// <summary>Entfernt einen einzelnen Eintrag ohne kompletten Ordner-Rebuild (z. B. beim Aussortieren).</summary>
    public string? RemoveAt(int index)
    {
        if (index < 0 || index >= Files.Count) return Current;
        Files.RemoveAt(index);
        if (Files.Count == 0) Index = -1;
        else if (index < Index) Index--;
        else if (Index >= Files.Count) Index = Files.Count - 1;
        return Current;
    }

    /// <summary>Fügt einen Eintrag an der gewünschten Position wieder ein (z. B. Rückgängig beim Aussortieren).</summary>
    public string? InsertAt(int index, string path)
    {
        path = Path.GetFullPath(path);
        int existing = Files.FindIndex(f => string.Equals(f, path, PathComparison));
        if (existing >= 0)
        {
            Index = existing;
            return Current;
        }
        int pos = Math.Clamp(index, 0, Files.Count);
        Files.Insert(pos, path);
        Index = pos;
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
        _watcher = null;
        if (Directory == null) return;
        try
        {
            _watcher = new FileSystemWatcher(Directory) { EnableRaisingEvents = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            _watcher.Created += (_, _) => Kick();
            _watcher.Deleted += (_, _) => Kick();
            _watcher.Renamed += (_, _) => Kick();
        }
        catch { }

        _debounce ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _debounce.Tick -= OnDebounce;
        _debounce.Tick += OnDebounce;
    }

    private void Kick()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _debounce?.Stop();
            _debounce?.Start();
        });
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
