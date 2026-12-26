# Änderungsprotokoll

Die Versionsnummer folgt dem Schema *Haupt.Neben*: Jede Funktion und jede Lieferung erhöht die Nebenversion. Sie steht in `LuxoraView.csproj` (`<Version>`), im Installer (`AppVersion`) und im Dialog „Über LuxoraView“. Die Versionen bis 1.18 sind rückwirkend ab 1.0 gezählt.

## 1.20

- Kontaktdaten eingetragen: Webseite http://luxoraview.de und E-Mail support@luxoraview.de (Lizenzvertrag, Website, Impressum, Datenschutz).

## 1.19

- Lizenzvertrag und Drittanbieter-Lizenzen (ThirdPartyNotices) werden mitgeliefert und im Setup angezeigt; Änderungsprotokoll auf Deutsch und Englisch.
- Neue Website mit eigenem kleinem CMS (Deutsch, Englisch, Französisch, Spanisch, Italienisch).
- Die Versionsnummer steigt ab jetzt mit jeder Lieferung.

## 1.18

- Vorschauleiste: Ein Klick auf eine Miniatur öffnet das Bild wieder.

## 1.17

- Das Fenster öffnet sich auf dem Bildschirm, auf dem der Explorer lag, auch beim erneuten Öffnen einer Datei in einer laufenden Instanz.

## 1.16

- Der Über-Dialog nennt alle unterstützten Formate (u. a. PSB, AI, PS, EMF/WMF, JXR, QOI, PCX, DPX, FITS, DICOM, animiertes HEIC, alle LibRaw-RAW) und „Mehrere Bilder drucken“.
- Der Ghostscript-Hinweis nennt PDF, AI, PS und EPS.

## 1.15

- Neu: **Mehrere Bilder drucken** (Datei-Menü). Beliebige Bilder des Ordners, 1 bis 35 pro Seite als Kontaktabzug, Seitenvorschau mit Blättern, Drucker, Papier und Qualität, auf Wunsch zugeschnitten und mit Dateinamen.

## 1.14

- Viele weitere Formate: alle von LibRaw gelesenen RAW-Endungen (3FR, IIQ, KDC, MRW, NRW, RWL, SR2, SRW …), TGA, DDS, EXR, HDR, JPEG 2000, PNM/PBM/PGM/PPM/PAM, PCX, SGI, QOI, XCF, DPX, FITS, DICOM u. a., PSB, EMF/WMF, DIB/RLE/CUR.
- PDF, AI und PS (erste Seite, über Ghostscript); JPEG XR über Windows.
- Animiertes HEIC/HEIF (Bildsequenzen, Dauer je Bild aus der Datei).

## 1.13

- Vorladen der Nachbarbilder einstellbar: aus oder 1, 2 oder 3 Bilder je Seite (Einstellungen → Leistung).

## 1.12

- Anordnung unten wie zuvor: Bedienelemente oben, Vorschauleiste darunter.

## 1.11

- Neuer Dialog „Über LuxoraView“: Logo, Version, Formate, Funktionen, verwendete Komponenten mit Lizenzen, Lizenzordner öffnen, Versionsinfo kopieren.

## 1.10

- Bild-Zwischenspeicher für die je drei nächsten Bilder nach links und rechts, einschließlich der Vorschaubilder.

## 1.9

- Druckdialog im Stil der Windows-Fotoanzeige: Vorschau, Fotoformate, Mehrfachabzüge.
- E-Mail mit Anhang für klassisches Outlook (COM) und als .eml-Entwurf.

## 1.8

- Installer: Schließt nur noch laufende LuxoraView-Programme; gesperrte Dateien werden beim Neustart ersetzt.

## 1.7

- Oberfläche in Deutsch, Englisch, Französisch, Spanisch und Italienisch.

## 1.6

- Texterkennung (OCR) in Deutsch, Englisch, Französisch, Spanisch und Italienisch, auch mehrsprachig; die Sprachpakete lassen sich installieren.

## 1.5

- Höher aufgelöstes Hineinzoomen bei Vektorformaten.
- Nur noch eine Programminstanz: Es erscheint immer die zuletzt geöffnete Datei.
- GIF zeigt zuerst das erste Einzelbild statt „Lädt“.

## 1.4

- Fenstermodus: PNGs werden vollständig skaliert, halbtransparenter Fensterhintergrund, Abschneiden in kleinen Fenstern behoben.
- Kleine Bilder lassen sich auf Fenstergröße vergrößern.

## 1.3

- Installer (Inno Setup) mit Komponenten je Dateityp, Standard-Zuordnung, .NET-10-Desktop-Runtime, Ghostscript und Miniatur-Provider.

## 1.2

- LibRaw 0.22.3 für echtes Entwickeln von RAW-Dateien.
- Ghostscript lässt sich per winget installieren.

## 1.1

- Neue Formate und Wege: PSD, RAW, Affinity-Vorschau, AVIF, EPS; SFTP mit Hostkey-Pinning.
- Explorer-Miniaturen für PSD, RAW, Affinity und EPS.

## 1.0

- Erste vollständige Fassung nach dem Pflichtenheft: Viewer für JPG, PNG, GIF, WebP, APNG, TIFF, BMP, SVG u. a., animierte Formate, Vorschauleiste mit Auto-Ausblenden, halbtransparenter Vollbildmodus, Mausrad-Zoom und Verschieben.
- Navigation vor und zurück in der Reihenfolge des Explorers, Drehen, Metadaten entfernen, Drucken, Scannen, Texterkennung (OCR), Schwärzen, E-Mail, Upload (Ordner, UNC, WebDAV, FTPS), Infoleiste, Drag & Drop, Hardwarebeschleunigung/OpenCL, Dateizuordnungs-Werkzeug.
