namespace LuxoraView.Services;

/// <summary>Texte der Hilfe, der Tastenkürzel-Übersicht und der Erststart-Tour (Deutsch = Quelle; Übersetzungen stehen in <see cref="LocTable"/>).</summary>
internal static class HelpContent
{
    public static readonly (string Title, string Text)[] Guide =
    {
        ("Bilder öffnen", "Doppelklick im Explorer, Ziehen und Ablegen oder Strg+O. Mit den Pfeiltasten blätterst du in der Reihenfolge des Explorers, die Vorschauleiste unten springt zu jedem Bild."),
        ("Ansicht", "Das Mausrad zoomt um den Mauszeiger, Ziehen verschiebt das Bild, ein Doppelklick wechselt zwischen Einpassen und 100 %. R dreht die Ansicht; „Drehung in Datei speichern“ im Menü schreibt die Drehung in die Datei."),
        ("Diashow", "Leertaste oder F5 startet die Diashow in einem eigenen Vollbildfenster auf dem Bildschirm deiner Wahl. Umschalt+F5 öffnet die Einstellungen (Übergang, Bildinfos, Zufall). Eine Leiste erscheint bei Mausbewegung."),
        ("Aussortieren", "Entf verschiebt das Bild samt RAW/JPG-Partner und Sidecars in den Unterordner „_aussortiert“, Strg+Z macht es rückgängig. Gelöscht wird nichts; den Ordner leerst du von Hand."),
        ("Vergleichen", "Strg+Klick auf Miniaturen markiert Bilder, C zeigt 2 bis 4 davon nebeneinander, auf Wunsch mit synchronem Zoom (Z)."),
        ("Weitergeben und Bearbeiten", "Das Menü (☰) bietet Drucken, Scannen, Text erkennen und schwärzen, E-Mail, Upload, Metadaten entfernen und die Übergabe an Affinity (Strg+E). Ein Rechtsklick auf das Bild öffnet die wichtigsten Aktionen; die seitlichen Maustasten blättern."),
    };

    public static readonly (string Group, (string Desc, string Keys)[] Items)[] Shortcuts =
    {
        ("Blättern", new (string, string)[]
        {
            ("←  →  Bild auf/Bild ab", "←  →  PgUp  PgDn"),
            ("Erstes / letztes Bild", "Home  End"),
            ("Seitliche Maustasten", "Maus 4 / 5"),
        }),
        ("Ansicht", new (string, string)[]
        {
            ("Zoomen um den Mauszeiger", "Mausrad"),
            ("Einpassen", "0  F"),
            ("100 %", "1"),
            ("Hinein- / herauszoomen", "+  −"),
            ("Ansicht drehen", "R  Umschalt+R"),
            ("Vollbild", "F11  Enter"),
            ("Histogramm und Bildinfo", "I"),
        ("RAW-Entwicklung (Weißabgleich, Helligkeit, Lichter)", "D"),
        ("HDR-Ansicht (Direct3D)", "H"),
        ("Vollbild verlassen", "Esc"),
        }),
        ("Diashow", new (string, string)[]
        {
            ("Starten (mit Einstellungen: Umschalt+F5)", "Leertaste  F5"),
            ("In der Show: Pause", "Leertaste"),
            ("In der Show: Übergang, Zufall, Wiederholen, Infos", "T  S  L  I"),
            ("In der Show: Sekunden pro Bild", "+  −"),
        }),
        ("Aussortieren und Vergleichen", new (string, string)[]
        {
            ("Aussortieren", "Entf"),
            ("Aussortieren rückgängig", "Strg+Z"),
            ("Bild zum Vergleich markieren", "Strg+Klick"),
            ("Vergleichen", "C"),
            ("Vergleich: Zoom synchron, Anzahl, im Viewer öffnen", "Z  2 3 4  Enter"),
        }),
        ("Datei und Programm", new (string, string)[]
        {
            ("Öffnen", "Strg+O"),
            ("Drucken", "Strg+P"),
            ("Bild kopieren", "Strg+C"),
            ("In Affinity bearbeiten", "Strg+E"),
            ("Im Explorer zeigen", "Strg+L"),
            ("Hilfe und Tastenkürzel", "F1"),
        }),
    };

    public static readonly (string Title, string Text)[] Tour =
    {
        ("Willkommen bei LuxoraView", "LuxoraView zeigt Fotos, RAW-Dateien, Grafiken und Dokumente in über 100 Formaten. Diese kurze Tour zeigt das Wichtigste; du findest sie später im Menü unter „Einführung zeigen“."),
        ("Blättern und Zoomen", "Mit den Pfeiltasten oder der Vorschauleiste wechselst du das Bild. Das Mausrad zoomt, Ziehen verschiebt, ein Doppelklick passt ein oder zeigt 100 %."),
        ("Diashow, Vergleich, Aussortieren", "Leertaste startet die Diashow (auch auf einem zweiten Bildschirm). C vergleicht Bilder nebeneinander, Entf sortiert ein Bild in den Ordner „_aussortiert“ aus, Strg+Z holt es zurück."),
        ("Menü und Hilfe", "Drucken, Scannen, Text erkennen, E-Mail, Upload und mehr stecken im Menü (☰) und im Rechtsklick-Menü auf dem Bild. F1 zeigt alle Tastenkürzel und eine Kurzanleitung."),
    };
}
