using System.Globalization;
using ImageMagick;

namespace LuxoraView.Thumbnailer;

/// <summary>
/// freedesktop.org-Thumbnailer für LuxoraView (PSD, PSB, Kamera-RAW, Affinity, EPS).
/// Aufruf gemäß Thumbnailer-Spezifikation:
///   luxoraview-thumbnailer -s &lt;size&gt; &lt;input-uri-or-path&gt; &lt;output.png&gt;
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        if (!TryParseArgs(args, out int size, out string? inputArg, out string? outputPath, out bool showHelp))
        {
            PrintUsage(Console.Error);
            return 2;
        }

        if (showHelp)
        {
            PrintUsage(Console.Out);
            return 0;
        }

        string inputPath = ResolveInputPath(inputArg!);
        if (!File.Exists(inputPath))
        {
            Console.Error.WriteLine($"luxoraview-thumbnailer: Datei nicht gefunden: {inputPath}");
            return 1;
        }

        try
        {
            string ext = Path.GetExtension(inputPath);
            using var fs = File.OpenRead(inputPath);
            using var img = Extractors.Extract(fs, ext, size);
            if (img is null)
            {
                Console.Error.WriteLine($"luxoraview-thumbnailer: Keine Vorschau extrahierbar für: {inputPath}");
                return 1;
            }

            img.AutoOrient();

            uint maxDim = (uint)size;
            if (img.Width > maxDim || img.Height > maxDim)
            {
                img.Thumbnail(new MagickGeometry(maxDim, maxDim) { Greater = true });
            }

            img.Strip();

            string? outDir = Path.GetDirectoryName(Path.GetFullPath(outputPath!));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);

            img.Write(outputPath!, MagickFormat.Png);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"luxoraview-thumbnailer: Fehler: {ex.Message}");
            return 1;
        }
    }

    private static bool TryParseArgs(string[] args, out int size, out string? input, out string? output, out bool showHelp)
    {
        size = 256;
        input = null;
        output = null;
        showHelp = false;

        var positional = new List<string>(2);
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a is "-h" or "--help")
            {
                showHelp = true;
                return true;
            }
            if (a is "-s" or "--size")
            {
                if (i + 1 >= args.Length || !TryParseSize(args[++i], out size))
                    return false;
            }
            else if (a.StartsWith("-s", StringComparison.Ordinal) && a.Length > 2)
            {
                if (!TryParseSize(a[2..], out size))
                    return false;
            }
            else if (a.StartsWith("--size=", StringComparison.Ordinal))
            {
                if (!TryParseSize(a[7..], out size))
                    return false;
            }
            else if (a == "--")
            {
                for (int j = i + 1; j < args.Length; j++)
                    positional.Add(args[j]);
                break;
            }
            else if (a.StartsWith('-'))
            {
                return false;
            }
            else
            {
                positional.Add(a);
            }
        }

        if (positional.Count != 2) return false;
        input = positional[0];
        output = positional[1];
        return !string.IsNullOrWhiteSpace(input) && !string.IsNullOrWhiteSpace(output);
    }

    private static bool TryParseSize(string value, out int size)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out size) && size > 0)
        {
            size = Math.Clamp(size, 16, 4096);
            return true;
        }
        size = 256;
        return false;
    }

    private static string ResolveInputPath(string arg)
    {
        if (arg.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(arg, UriKind.Absolute, out var uri) &&
            uri.IsFile)
        {
            return uri.LocalPath;
        }
        return arg;
    }

    private static void PrintUsage(TextWriter w)
    {
        w.WriteLine("Verwendung: luxoraview-thumbnailer [-s <size>] <input-uri-or-path> <output.png>");
    }
}
