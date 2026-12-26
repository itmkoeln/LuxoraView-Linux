namespace LuxoraView.Services;

/// <summary>
/// Unter Linux lässt sich die aktuelle Sortierreihenfolge eines geöffneten Dateimanager-Fensters
/// nicht zuverlässig abfragen. Gibt immer null zurück – der Aufrufer fällt auf Namenssortierung zurück.
/// </summary>
internal static class ExplorerOrder
{
    /// <summary>Gibt unter Linux immer null zurück (Aufrufer nutzt natürliche Namenssortierung).</summary>
    public static List<string>? TryGetOrder(string directory) => null;
}
