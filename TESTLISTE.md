# Testliste LuxoraView 1.22 bis 1.33

Die Versionen wurden ohne Compiler und ohne Windows entwickelt. Bitte nach dem ersten erfolgreichen Build in dieser Reihenfolge prüfen und Auffälliges (mit Fehlermeldung) zurückmelden.

## Build
- [ ] `dotnet restore`/Build läuft; `packages.lock.json` entsteht (ins Repository aufnehmen)
- [ ] Magick.NET 15 und FluentFTP 55: falls Compilerfehler, die Meldungen schicken

## 1.22 Sicherheit und Stabilität
- [ ] JPG, PNG, GIF, TIFF, WebP, HEIC, PSD, SVG, PDF öffnen (auch eine falsch benannte Datei, z. B. PNG als .jpg)
- [ ] Eine Textdatei mit der Endung .svg/.png öffnen: Fehlermeldung statt Absturz
- [ ] Animiertes PNG/GIF/WebP öffnen
- [ ] Mehrseitiges TIFF drehen und „Drehung in Datei speichern“: alle Seiten bleiben, Erstelldatum bleibt
- [ ] Metadaten entfernen (JPEG, PNG, TIFF, GIF): Datei bleibt öffnbar, keine `.lvtmp` übrig
- [ ] Upload: Ordner, SFTP (Hostkey-Abfrage), FTPS (auch mit selbstsigniertem Zertifikat), WebDAV über https
- [ ] WebDAV mit `http://` und Anmeldung wird abgelehnt
- [ ] Browser-Player mit einem Dateinamen, der ein Apostroph enthält (`O'Brien.webp`)
- [ ] E-Mail mit großem Anhang (> 100 MB) senden
- [ ] Einstellungen speichern, Programm neu starten

## 1.23/1.24 RAW mit 16 Bit
- [ ] RAW öffnen: Bildinfo zeigt „16 Bit/Kanal“; Himmelsverlauf ohne Stufen
- [ ] RAW ohne `libraw.dll` (zum Test umbenennen): Rückfall auf Windows-Codec/eingebettete Vorschau
- [ ] Sehr großes RAW: Speicherbedarf beobachten

## 1.21 Aussortieren
- [ ] Entf verschiebt nach `_aussortiert` (mit RAW+JPG-Paar und XMP), Strg+Z holt zurück
- [ ] Ein gleichnamiges PNG/Video bleibt liegen
- [ ] Ordner `_aussortiert` ansehen, „Zurückholen“, Namensdopplung `_2`
- [ ] Schreibgeschützter Ordner: Hinweis statt Absturz

## 1.25 Diashow
- [ ] Start mit Leertaste/F5: Dialog erscheint, Bildschirm wählbar (zwei Monitore, Beamer)
- [ ] Alle vier Übergänge; Ken Burns ohne Flackern
- [ ] Pause, Pfeile, T/S/L/I, +/−, Medientasten
- [ ] Video und animiertes GIF laufen bis zum Ende
- [ ] Bildinfos (Datum, Kamera) bei JPEG mit EXIF; Datei ohne EXIF
- [ ] Nach Esc steht der Viewer beim zuletzt gezeigten Bild
- [ ] Fenster liegt vollständig auf dem gewählten Monitor (gemischte Skalierung 100 %/150 %)

## 1.26 Vergleich
- [ ] C ohne Markierung: aktuelles Bild + Nachbar
- [ ] Strg+Klick auf 2 bis 4 Miniaturen (Haken sichtbar), dann C
- [ ] Z synchron/getrennt, Mausrad, Verschieben, 0 und 1
- [ ] 2/3/4 und Pfeile; Enter öffnet das aktive Bild im Viewer
- [ ] Zwei Bilder mit verschiedener Auflösung: gleicher Ausschnitt im Sync-Modus

## 1.27 Tempo
- [ ] Ordner mit mehreren tausend Bildern öffnen: erstes Bild sofort, Leiste folgt
- [ ] Explorer-Sortierung weiterhin korrekt, wenn ein Explorer-Fenster offen ist
- [ ] RAW: erst Vorschau, dann Entwicklung (kurzes „Nachschärfen“ ist normal)
- [ ] Zweites Öffnen eines RAW-/WebP-Ordners: Miniaturen sofort (Cache); Größe in den Einstellungen, „Leeren“
- [ ] Durch 5000 Miniaturen scrollen: Arbeitsspeicher bleibt flach

## 1.28 Bedienung
- [ ] F1 öffnet das Hilfe-Fenster (Tastenkürzel und Kurzanleitung), Schließen mit Esc.
- [ ] Menü ☰ → „Hilfe und Tastenkürzel …“ und „Einführung zeigen“ funktionieren.
- [ ] Erststart: In `%AppData%\LuxoraView\settings.json` `TourDone` auf false setzen, Programm starten: die Einführung erscheint nach kurzer Zeit.
- [ ] Rechtsklick auf das Bild öffnet das Menü; im Schwärzen-Modus erscheint es nicht.
- [ ] Seitliche Maustasten blättern vor und zurück.
- [ ] Sprache umstellen: Hilfe und Einführung erscheinen in der gewählten Sprache.

## 1.29 Farbe und Info
- [ ] Ein JPG mit AdobeRGB-Profil: Farben wirken auf einem Weitgamut-Monitor gesättigter als zuvor, auf sRGB-Monitor unverändert. Einstellung „Farben mit dem Monitorprofil“ aus: wie vorher.
- [ ] Taste I zeigt das Panel mit Histogramm, Dateidaten, Monitorprofil; es folgt beim Blättern; es bleibt nach Neustart offen/zu.
- [ ] Sehr helles Bild: Warnung „Lichter abgeschnitten“; sehr dunkles: „Tiefen abgesoffen“.
- [ ] Große Bilder (z. B. 60 MP) öffnen ohne spürbare Verzögerung; Kopieren in die Zwischenablage liefert weiterhin das Original.

## 1.30 RAW-Entwicklung
- [ ] Bei einem RAW-Bild Taste D: Panel erscheint rechts; bei JPG ist der Menüpunkt grau, D öffnet trotzdem das Panel (wirkt nur auf RAW).
- [ ] Helligkeit-Regler: Bild wird nach kurzer Pause heller/dunkler; Zoom bleibt.
- [ ] Weißabgleich „Kamera“ und Temperatur ±: Farbstich ändert sich in die erwartete Richtung.
- [ ] Lichter „Rekonstruieren“ bei einem überbelichteten Bild: Himmel zeigt weniger reines Weiß.
- [ ] „Zurücksetzen“ stellt den Zustand von 1.29 her. Neustart behält die Werte.

## 1.31 Verteilung
- [ ] `installer\build-dist.ps1` läuft durch und legt in `installer\Dist` Setup, beide ZIPs und `winget\*.yaml` ab.
- [ ] Setup fragt nach „für alle Benutzer / nur für mich“. „Nur für mich“: kein UAC, Installation unter %LocalAppData%\Programs; Dateitypen und Start funktionieren, keine Miniaturen (erwartet).
- [ ] Portable ZIP entpackt auf einen USB-Stick: Start ok; Einstellungen landen in `Data` neben der EXE, nicht in %AppData%.
- [ ] Selbstenthaltende Variante startet auf einem Rechner ohne .NET 10.
- [ ] `winget validate installer\Dist\winget` meldet keine Fehler.

## 1.32 HDR-Ansicht
- [ ] Neue NuGet-Pakete werden wiederhergestellt (Vortice.Direct3D11, Vortice.DXGI 3.8.3); Build ohne Fehler. Falls Compilerfehler in `Rendering\HdrRenderer.cs`: Meldung schicken.
- [ ] Taste H öffnet ein Fenster mit dem Bild; Titel zeigt „HDR an (… Nit)“ oder „HDR aus“.
- [ ] Windows-HDR einschalten (Win+Alt+B): Titel wechselt auf „HDR an“; ein RAW-Foto mit Lichtern (Himmel, Lampen) zeigt hellere Spitzlichter als in der normalen Ansicht.
- [ ] Mausrad zoomt um den Zeiger, Ziehen verschiebt, 0/1/F11/Esc, Pfeiltasten wechseln das Bild, Auf/Ab ändert die Belichtung, [ ] ändert den SDR-Weißpegel.
- [ ] Ein JPG sieht in der HDR-Ansicht (bei HDR an) nicht greller aus als im normalen Viewer; wenn doch: SDR-Weißpegel mit [ ] angleichen.
