using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>Lädt ein Bild für die HDR-Ansicht: RAW linear über LibRaw, alles andere über den normalen Lader (sRGB-kodiert).</summary>
internal static class HdrDecoder
{
    /// <summary>Verstärkung für lineare RAW-Daten: 1,0 = Sensorweiß; ein mittleres Grau (ca. 0,2) soll etwa SDR-Weiß erreichen.</summary>
    public const double RawGain = 4.0;

    public static (BitmapSource Bitmap, bool Linear) Decode(string path, CancellationToken ct)
    {
        var kind = FormatCatalog.Get(path)?.Kind;
        if (kind == FormatKind.Raw && LibRawDecoder.IsAvailable)
        {
            var r = new LoadedImage { Path = path };
            var errors = new List<string>();
            if (LibRawDecoder.TryDecode(path, r, errors, linear: true) && r.First != null)
                return (r.First, true);
        }
        var img = ImageLoader.Load(path, ct);
        if (img.First == null) throw new InvalidOperationException(Loc.T("Dieses Format kann nicht angezeigt werden."));
        return (img.First, false);
    }
}
