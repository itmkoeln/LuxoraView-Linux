# LuxoraView

Schneller, moderner Fotoviewer für Windows im Stil von Picasa 3.9 – nur der Viewer, ohne Bibliothek und ohne Bearbeitungsfunktionen (dafür die Übergabe an Affinity).

* **Sprache / Plattform:** C# 13, WPF, .NET 10 (`net10.0-windows10.0.19041.0`), nur Windows x64, ab Windows 10 (1809)
* **Öffnen:** `LuxoraView.sln` in Visual Studio 2026 → Build → Start (NuGet-Pakete werden automatisch geladen)
* **Publish (Beispiel):** `dotnet publish src/LuxoraView -c Release -r win-x64 --self-contained false`
* Es ist **kein** XnView/IrfanView-Code enthalten; alles ist von Grund auf neu.

> **Wichtiger Hinweis:** Der Code wurde ohne Compiler geschrieben und nur statisch geprüft (kein .NET SDK in der Entwicklungsumgebung).
> Rechne beim ersten Build mit wenigen kleinen Compiler-Anpassungen, vor allem bei Magick.NET-, FluentFTP- und SSH.NET-API-Details (Versionen sind fest eingetragen: Magick.NET 15.1.1, FluentFTP 55.1.0, SSH.NET 2026.0.1, WebView2 1.0.4370.26, SharpVectors 1.8.6; `packages.lock.json` entsteht beim ersten Restore und gehört ins Repository).

## Bedienung

| Aktion | Bedienung |
|---|---|
| Vorheriges / nächstes Foto | `←` `→`, `Bild↑/↓`, Pfeil-Buttons unten, Klick auf Vorschaubild |
| Vergleich | `C`: markierte Bilder (Strg+Klick auf Miniaturen) oder das aktuelle Bild mit den Nachbarn, 2 bis 4 nebeneinander, Zoom synchron oder getrennt (`Z`) |
| Diashow | Button `▶` zwischen den Pfeilen, `Leertaste`, `F5` (Einrichtungsdialog; `Umschalt+F5` öffnet ihn immer). Eigenes Vollbildfenster auf wählbarem Bildschirm; Überblenden, Schieben, Zoom/Schwenk, Schnitt; Bildinfos; Leiste bei Mausbewegung; Medientasten |
| Zoomen | Mausrad (um den Mauszeiger), `+`/`−`, Slider, Doppelklick = Einpassen ↔ 100 % |
| Verschieben | Bild mit der Maus ziehen |
| Vollbild (halbtransparent) | `F11` / `Enter` / Button oben rechts, `Esc` beendet |
| Drehen | `R` (rechts) / `Umschalt+R` (links), Buttons; „Drehung in Datei speichern“ im Menü |
| 1:1 / Einpassen | `1` / `0` oder `F` |
| Menü | Button `⋮` oben rechts |
| Öffnen / Drucken / Kopieren | `Strg+O` / `Strg+P` / `Strg+C` |
| Aussortieren / zurückholen | `Entf` (Bild samt RAW/JPG-Partner und Sidecars nach `_aussortiert`, danach nächstes Bild) / `Strg+Z` |
| In Affinity bearbeiten | `Strg+E` (Button nur sichtbar, wenn Affinity gefunden wurde) |
| Datei im Explorer zeigen | `Strg+L` |

Die Vorschauleiste, Navigation und Info-Leiste blenden nach ca. 2 s ohne Mausbewegung aus (einstellbar).

**Zwischenspeicher:** LuxoraView lädt die je 1–3 nächsten Bilder nach links und rechts samt Vorschaubildern im Voraus (Einstellungen → Leistung: Aus / 1 / 2 / 3 Bilder je Seite, Standard 3; mehr Bilder brauchen mehr Arbeitsspeicher).

**Über LuxoraView:** Menü → „Über LuxoraView“ zeigt Logo, Version, Formate, Funktionen, verwendete Komponenten mit Lizenzen; dort lässt sich der Lizenzordner öffnen und die Versionsinfo kopieren.

**E-Mail:** Klassisches Outlook wird per COM mit angehängter Datei geöffnet; andere Programme erhalten einen `.eml`-Entwurf, sonst liegt die Datei in der Zwischenablage (zusammen mit einem `mailto:`-Fenster).

## Stand der 21 Punkte

| # | Punkt | Stand |
|---|---|---|
| 1 | Nur Viewer, GIF **animiert**, WebP | ✔ GIF, WebP, APNG animiert; animiertes HEIC/HEIF (Bildsequenzen, ungetestet); AVIF/WebM-Animation über Player-Schaltfläche |
| 2 | Vorschauleiste unten mit Auto-Fade | ✔ |
| 3 | Formatliste | ✔ siehe Tabelle unten |
| 4 | Halbtransparenter Vollbildmodus | ✔ rahmenloses, den Monitor füllendes Fenster mit abgedunkeltem, durchscheinendem Hintergrund (Deckkraft einstellbar) |
| 5 | Visual-Studio-2026-Projekt, C#, x64, Win10+ | ✔ |
| 6 | Zoom mit Mausrad, Verschieben mit Maus | ✔ |
| 7 | Dateizuordnungs-Tool | ✔ Menü → „Dateizuordnungen …“ (auch `LuxoraView.exe --associations`) |
| 8 | Bedienelemente unten, anklickbare Bilder, Pfeiltasten | ✔ |
| 9 | Mini-Zoom +/− und Affinity-Übergabe | ✔ Affinity wird beim Erststart gesucht (Programme & Features, Standardpfade, Store-Alias); sonst ausgeblendet; manuell in den Einstellungen wählbar |
| 10 | `<` `▶` `>` nach Explorer-Sortierung | ✔ nutzt die aktuelle Reihenfolge eines **geöffneten Explorer-Fensters** für den Ordner; sonst Name (oder Sortierung im Menü: Name, Änderungs-/Erstelldatum, Größe, Typ, auf-/absteigend) |
| 11 | Dateipfad öffnen | ✔ „Im Explorer zeigen“ (markiert die Datei) + Pfad kopieren |
| 12 | Drehen links/rechts | ✔ |
| 13 | Persönliche Informationen entfernen | ✔ Dialog zeigt gefundene Metadaten (GPS usw. markiert); JPEG/PNG **verlustfrei**, sonst per Magick; Kopie oder Original |
| 14 | Modernere UI | ✔ dunkles Fluent-artiges Design, Glas-Leisten, Segoe-Fluent-Icons |
| 15 | Name | ✔ **LuxoraView** |
| 16 | Logo | ✔ `Assets/logo.svg`, `logo.png`, `luxoraview.ico` (Linse mit Sonne/Berg, Lichtstrahlen) |
| 17 | Drucken, Scannen, OCR, Schwärzen, Mail, Upload/Kopieren | ✔ Drucken (zusätzlich „Mehrere Bilder drucken“: 1–35 Bilder pro Seite als Kontaktabzug mit Seitenvorschau); Drucken (Dialog im Stil der Windows-Fotoanzeige mit Vorschau, Fotoformaten und Mehrfachabzügen; per Einstellung auch der Standard-Windows-Druckdialog), Scannen (WIA), OCR (eingebaute Windows-OCR, keine Zusatzpakete), Schwärzen (automatisch: E-Mail, Telefon, Adresse, IBAN, URL, eigene Begriffe + manuelle Rechtecke; Speichern brennt Schwarz in die Pixel), E-Mail (klassisches Outlook per COM mit Anhang; sonst .eml-Entwurf mit Anhang für das Standard-Mailprogramm; zuletzt Zwischenablage + neue Mail), Upload in Ordner/Laufwerk/UNC (Resilio, pCloud, OneDrive, Nextcloud-Sync-Ordner), WebDAV, FTPS, SFTP; Passwörter DPAPI-verschlüsselt |
| 18 | Infoleiste Auflösung, Format, Bit-Tiefe, Dateiname | ✔ |
| 19 | Kein Organizer / keine Bearbeitung | ✔ |
| 20 | Drag & Drop auf Icon/Fenster | ✔ (Dateipfad wird als Argument übergeben; auch Ordner) |
| 21 | Hardwarebeschleunigung / OpenCL | ✔ WPF-GPU-Rendering abschaltbar; OpenCL für ImageMagick optional |

## Formate und wie sie geladen werden

| Format | Weg |
|---|---|
| JPG/JPEG/JFIF, PNG, BMP, TIFF, ICO | Windows WIC (schnell), Fallback Magick.NET |
| GIF, animiertes WebP, APNG | Magick.NET (Coalesce) bzw. eigener APNG-Decoder, Wiedergabe mit Original-Timing/Loops |
| WebP, AVIF, HEIC/HEIF, JXL, PSD | Magick.NET (unabhängig von Store-Codecs), Fallback WIC |
| SVG | SharpVectors, wird mit 2048 px Kantenlänge gerendert |
| EPS | Magick.NET (volle Auflösung, **benötigt Ghostscript** – Menü → „Ghostscript installieren …“ startet `winget install ArtifexSoftware.GhostScript`, Magick.NET findet es danach automatisch); ohne Ghostscript eingebettete TIFF-/EPSI-Vorschau (Hinweis wird angezeigt) |
| RAW (alle von LibRaw gelesenen Endungen: ORF, RAF, ARW, NEF, CR2, CR3, CRW, DNG, RW2, PEF, X3F, RAW, 3FR, ARI, BAY, CS1, DCR, DCS, DRF, ERF, FFF, GPR, IIQ, K25, KDC, MDC, MEF, MOS, MRW, NRW, PXN, RWL, SR2, SRF, SRW) | 1) LibRaw 0.22.3 (`libraw.dll` ist enthalten → echtes Entwickeln des Rohbilds in 16 Bit), 2) Windows-RAW-Codec („RAW-Bilderweiterung“), 3) Magick, 4) größtes eingebettetes JPEG der Datei (Hinweis wird angezeigt) |
| Weitere Pixelformate: TGA, DDS, EXR, HDR, PFM, JPEG 2000 (JP2/J2K/J2C/JPC), PBM/PGM/PPM/PNM/PAM, WBMP, XBM/XPM/XWD, PCX/DCX, SGI, Sun, PICT, QOI, FITS, DICOM, XCF (GIMP, zusammengefügt), DPX, Cineon, MIFF, MTV, OTB, Palm, PGX, PSB | Magick.NET zuerst, Fallback WIC |
| DIB, RLE (Windows-Bitmap), CUR, JPEG XR (JXR/WDP/HDP) | Windows WIC, Fallback Magick.NET (JPEG XR nur über den Windows-Codec) |
| EMF, WMF | Magick.NET (Windows-GDI) |
| PDF (erste Seite), AI, PS, EPSI | Magick.NET über **Ghostscript** (wie EPS), Hineinzoomen rendert neu; werden nicht in der Dateizuordnung angeboten |
| Animiertes HEIC/HEIF (Bildsequenzen) | Erkennung und Bilddauern aus der Datei (ISO-BMFF `moov`/`stts`), Bilder über Magick.NET; liefert der Decoder nur das erste Bild, erscheint ein Hinweis |
| Affinity (`.afphoto`, `.af`, `.afdesign`, `.afpub`, `.ao`) | eingebettetes Vorschaubild der Datei (nicht das volle Dokument) |
| WebM, animiertes AVIF | WPF `MediaElement` bzw. Schaltfläche „Animation abspielen“ → eingebetteter Player (Microsoft WebView2, Edge-Runtime nötig; sonst Edge/Standardbrowser) |

## Bekannte Grenzen / ehrlich gesagt

* **Nicht kompiliert und nicht getestet** (s. o.). Besonders testen: Explorer-Reihenfolge (COM-Interop), Scan (WIA), MAPI-Mail, FTPS/SFTP/WebDAV gegen echte Server, OCR-Sprachpakete, SVG-Rendering.
* **Dateizuordnung:** Windows 10/11 verbietet es Apps, den Standard still zu setzen. LuxoraView registriert sich (HKCU) und öffnet die Windows-Standard-Apps bzw. den „Öffnen mit“-Dialog pro Endung.
* **Explorer-Miniaturen für PSD, RAW, Affinity, EPS:** Das Projekt `LuxoraView.Thumbs` ist ein eigener COM-Miniatur-Provider (`IThumbnailProvider`; PSD: eingebettete Vorschau bzw. Composite-Decoder 8/16 Bit RGB/Graustufen, Affinity/RAW: eingebettete Vorschau, EPS: TIFF-/EPSI-Vorschau). Er wird mit der App gebaut und neben die EXE kopiert. Installation: Dialog „Dateizuordnung“ → „Miniaturen für PSD/RAW/Affinity/EPS …“ (einmalig UAC, nutzt `regsvr32`). **Ungetestet** – .NET-Shellerweiterungen sind von Microsoft nicht offiziell unterstützt; bei Problemen den Provider im selben Dialog wieder entfernen. Für Formate mit Windows-Codec (JPG, PNG, WebP, HEIC, AVIF mit Store-Erweiterung …) bleibt der Windows-Foto-Handler zuständig.
* **Affinity:** Das Format ist proprietär und nicht öffentlich dokumentiert; es gibt keinen freien Decoder. LuxoraView zeigt die in der Datei eingebettete Vorschau (nicht das volle Dokument) – Bearbeiten/Öffnen im Original über die Affinity-Schaltfläche.
* **LibRaw:** `libraw.dll` 0.22.3 (x64) liegt in `src/LuxoraView/Native/` und wird beim Build neben die EXE kopiert; Lizenz LGPL 2.1 / CDDL (Texte in `third_party/LibRaw/`). Wegen der LGPL bleibt die DLL ein separates, austauschbares Modul. Fehlt sie, greifen die übrigen RAW-Wege.
* **Animiertes AVIF:** ImageMagick/libheif liefert meist nur das erste Bild; „Animation abspielen“ nutzt WebView2/Edge.
* **Explorer-Sortierung** funktioniert nur, wenn für den Ordner ein Explorer-Fenster offen ist; ohne offenes Fenster Sortierung nach Name bzw. Menüwahl.
* **SFTP:** Hostkeys werden per Trust-on-first-use gepinnt (SHA256-Fingerprint, Rückfrage beim ersten Verbinden; bei geänderten Schlüsseln wird die Verbindung abgelehnt und gewarnt). Pins stehen in `%AppData%\LuxoraView\settings.json`.
* **Schwärzen:** Die OCR-Erkennung ist nie vollständig – Ergebnis immer prüfen, bevor die Kopie weitergegeben wird. Die Datei wird als neue PNG/JPEG ohne Original-Metadaten gespeichert.
* Windows-OCR benötigt installierte OCR-Sprachpakete (Einstellungen → Zeit & Sprache).

## Sprachen

* **Oberfläche:** Deutsch (Quellsprache), Englisch, Französisch, Spanisch, Italienisch. Einstellungen → „Sprache der Oberfläche“ (Standard: Systemsprache, nicht unterstützte Sprachen → Englisch); Wechsel wirkt nach Neustart. Übersetzungstabelle: `Services/LocTable.cs` (Schlüssel = deutscher Text), Mechanik: `Services/Loc.cs` (`Loc.T`, `Loc.F`, `Loc.Apply` für XAML). Die Übersetzungen sind nicht muttersprachlich geprüft.
* **OCR:** Deutsch, Englisch, Französisch, Spanisch, Italienisch über Windows-OCR-Sprachpakete; Standard „Mehrsprachig“ probiert alle installierten dieser Sprachen und nimmt das beste Ergebnis. Fehlende Pakete installiert Einstellungen → „Fehlende OCR-Sprachpakete installieren“ (Administrator, Windows Update).

## Installer

`installer\build-installer.ps1` (PowerShell, im Projektordner) veröffentlicht beide Projekte und erzeugt mit Inno Setup `installer\Output\LuxoraView-Setup-1.33.exe`. Der Installer bietet Komponenten zur Auswahl der Dateitypen (Standard, animiert, modern, Vektor/PSD, Affinity, RAW), den Miniatur-Provider, optional Ghostscript und das Öffnen der Windows-Standard-Apps. **Standard setzen:** Endungen ohne bisherige Zuordnung übernimmt LuxoraView direkt; bei Endungen mit bestehender Zuordnung (z. B. JPG, PNG) erlaubt Windows das nur über den Benutzer – dafür öffnet der Installer am Ende „Standard-Apps“. Der Installer ist ungetestet.

## Lizenz und Änderungsprotokoll

* **Lizenz:** LuxoraView ist Freeware (Lizenzvertrag `installer/license/Lizenz.de.txt`, englische Übersetzung `License.en.txt`). Das Setup zeigt den Vertrag an und installiert ihn zusammen mit `ThirdPartyNotices.txt` (alle Lizenzen der mitgelieferten Komponenten samt Lizenztexten) nach `{app}\licenses`; der Dialog „Über LuxoraView“ öffnet diesen Ordner.
* **Änderungsprotokoll:** `CHANGELOG.de.md` (Deutsch) und `CHANGELOG.md` (Englisch). Die Versionsnummer steigt mit jeder Lieferung.
* **Website:** `luxoraview-site` (eigenes kleines CMS, Deutsch, Englisch, Französisch, Spanisch, Italienisch) wird separat geliefert.

## Projektstruktur

```
src/LuxoraView/
  App.xaml(.cs)               Start, Kommandozeile (--register-all, --unregister-all, --associations)
  MainWindow / FullscreenWindow
  Views/                      ImageCanvas (Zoom/Pan), ViewerView (+Tools, +Redact)
  Dialogs/                    Einstellungen, Zuordnungen, Upload, Metadaten
  Services/                   ImageLoader, ApngDecoder, EmbeddedPreview, ExplorerOrder, FolderNavigator,
                              ThumbnailService, EditorLocator, FileAssociationService, MetadataStripper,
                              RotationSaver, OcrService, RedactionDetector, ScanService, MailService, TransferService
  Assets/                     logo.svg, logo.png, luxoraview.ico
src/LuxoraView.Thumbs/        COM-Miniatur-Provider (ThumbnailProvider, Extractors, PsdReader, ComStream)
```
