using System.IO;

namespace LuxoraView.Services;

/// <summary>
/// Aussortieren: verschiebt ein Bild samt gleichnamigen Dateien (RAW+JPG-Paar, Sidecars wie XMP)
/// in den Unterordner „_aussortiert“ desselben Ordners. Nichts wird gelöscht oder überschrieben.
/// </summary>
public static class CullService
{
    public const string FolderName = "_aussortiert";

    private static readonly HashSet<string> SidecarExt = new(StringComparer.OrdinalIgnoreCase)
        { ".xmp", ".xml", ".dop", ".pp3", ".aae", ".thm", ".pts", ".arp", ".on1", ".cos", ".cof" };

    public sealed record Move(string From, string To);

    public sealed class CullException : Exception
    {
        public CullException(string message, Exception? inner = null) : base(message, inner) { }
    }

    public static bool IsCullFolder(string? dir) =>
        !string.IsNullOrEmpty(dir) && string.Equals(Path.GetFileName(dir.TrimEnd('\\', '/')), FolderName, StringComparison.OrdinalIgnoreCase);

    private static bool IsPairable(string file) =>
        FormatCatalog.NormalizeExt(Path.GetExtension(file)) is "jpg" or "jpeg" or "jpe" or "jfif"
        || FormatCatalog.Get(file)?.Kind == FormatKind.Raw;

    /// <summary>
    /// Das Bild plus Zubehör mit demselben Namen: Sidecars (IMG_1.xmp, IMG_1.CR2.xmp) immer; ein RAW-/JPEG-Partner nur,
    /// wenn das Bild selbst RAW oder JPEG ist. Ein gleichnamiger Export (PNG, TIFF, PSD …) oder ein Video bleibt also liegen.
    /// </summary>
    public static List<string> GroupOf(string path)
    {
        bool pairable = IsPairable(path);
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var result = new List<string> { path };
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, stem + ".*"))
            {
                if (string.Equals(f, path, StringComparison.OrdinalIgnoreCase)) continue;
                var name = Path.GetFileName(f);
                // Treffer nur, wenn der Name exakt „Stamm.“ beginnt (nicht „Stamm2.jpg“ – der Filter oben erlaubt das nicht, aber sicher ist sicher)
                if (!name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)) continue;
                var ext = Path.GetExtension(f);
                if (SidecarExt.Contains(ext) || (pairable && IsPairable(f))) result.Add(f);
            }
        }
        catch { }
        return result;
    }

    /// <summary>Verschiebt das Bild und seine Begleitdateien. Bei Fehlern wird zurückgerollt.</summary>
    public static List<Move> MoveAside(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? throw new CullException(Loc.T("Ordner nicht gefunden."));
        if (IsCullFolder(dir)) throw new CullException(Loc.T("Dieses Bild liegt schon in „_aussortiert“."));
        var group = GroupOf(path);
        var target = Path.Combine(dir, FolderName);
        try { Directory.CreateDirectory(target); }
        catch (Exception ex) { throw new CullException(NoWrite(dir), ex); }

        return MoveGroup(group, target);
    }

    /// <summary>Zurückholen: aus „_aussortiert“ in den Ordner darüber.</summary>
    public static List<Move> Restore(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var parent = Path.GetDirectoryName(dir.TrimEnd('\\', '/')) ?? throw new CullException(Loc.T("Ordner nicht gefunden."));
        return MoveGroup(GroupOf(path), parent);
    }

    /// <summary>Macht die Verschiebungen rückgängig. Gibt die Zahl der nicht zurückgeholten Dateien zurück.</summary>
    public static int Undo(IEnumerable<Move> moves)
    {
        int failed = 0;
        foreach (var m in moves.Reverse())
        {
            try
            {
                if (!File.Exists(m.To)) { failed++; continue; }
                if (File.Exists(m.From)) { failed++; continue; }     // nie etwas überschreiben
                File.Move(m.To, m.From);
            }
            catch { failed++; }
        }
        return failed;
    }

    private static List<Move> MoveGroup(List<string> group, string targetDir)
    {
        var stem = Path.GetFileNameWithoutExtension(group[0]);
        // kleinste Nummer n, mit der keine Zieldatei existiert; alle Dateien einer Gruppe bekommen dieselbe Nummer
        string suffix = "";
        for (int n = 1; n < 10000; n++)
        {
            suffix = n == 1 ? "" : "_" + n;
            if (group.All(f => !File.Exists(Path.Combine(targetDir, TargetName(f, stem, suffix))))) break;
        }

        var done = new List<Move>();
        try
        {
            foreach (var f in group)
            {
                var to = Path.Combine(targetDir, TargetName(f, stem, suffix));
                MoveWithRetry(f, to);
                done.Add(new Move(f, to));
            }
        }
        catch (Exception ex)
        {
            Undo(done);
            var dir = Path.GetDirectoryName(group[0]) ?? "";
            if (ex is UnauthorizedAccessException) throw new CullException(NoWrite(dir), ex);
            throw new CullException(Loc.F("Aussortieren nicht möglich: {0}", ex.Message), ex);
        }
        return done;
    }

    private static string TargetName(string file, string stem, string suffix)
    {
        var name = Path.GetFileName(file);
        return stem + suffix + name.Substring(stem.Length);
    }

    private static void MoveWithRetry(string from, string to)
    {
        for (int i = 0; ; i++)
        {
            try { File.Move(from, to); return; }
            catch (IOException) when (i < 4 && File.Exists(from) && !File.Exists(to)) { Thread.Sleep(120); }
        }
    }

    private static string NoWrite(string dir) =>
        Loc.F("Aussortieren nicht möglich: Keine Schreibberechtigung für den Ordner „{0}“.", dir);
}
