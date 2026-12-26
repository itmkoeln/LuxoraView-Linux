# Änderungsprotokoll

Die Versionsnummer folgt dem Schema *Haupt.Neben*: Jede Funktion und jede Lieferung erhöht die Nebenversion. Sie steht in `LuxoraView.csproj` (`<Version>`), im Installer (`AppVersion`) und im Dialog „Über LuxoraView“. Die Versionen bis 1.18 sind rückwirkend ab 1.0 gezählt.

## 1.33

- Korrektur: Compilerfehler in der HDR-Ansicht (1.32) und in den Panels für Histogramm und RAW-Entwicklung (1.29, 1.30).

## 1.32

- Neu: **HDR-Ansicht** (Taste **H** oder Menü): eigenes Fenster mit Direct3D-11-Renderer und einer scRGB-Swapchain in 16 Bit Fließkomma. Bei eingeschaltetem Windows-HDR werden Helligkeiten über SDR-Weiß gezeigt; auf SDR-Monitoren wird das Bild weich in den normalen Bereich abgebildet. Mausrad = Zoom, Ziehen = Verschieben, Pfeiltasten = Bild wechseln, Auf/Ab = Belichtung, **[** und **]** = SDR-Weißpegel, **0** = Einpassen, **1** = 100 %, **F11** = Vollbild, **Esc** = zurück.
- RAW-Bilder werden für diese Ansicht mit LibRaw **linear** entwickelt, damit die Lichter ihren Spielraum behalten. Andere Formate erscheinen aus der normalen Dekodierung (SDR-Weiß).
- Grenzen: OpenEXR und Radiance werden weiter im normalen Wertebereich gelesen, ICC-Profile gelten in dieser Ansicht nicht, Gain Maps von HDR-HEIC/AVIF werden noch nicht ausgewertet. Neue NuGet-Pakete: Vortice.Direct3D11 und Vortice.DXGI.

## 1.31

- Neu: **Installer nur für dich, ohne Administratorrechte.** Beim Start fragt das Setup, ob für alle Benutzer oder nur für den aktuellen Benutzer installiert wird (auch `/CURRENTUSER` auf der Kommandozeile). Explorer-Miniaturen brauchen die Installation für alle Benutzer.
- Neu: **portable ZIP** (Einstellungen, Miniaturen-Zwischenspeicher und Farbprofile bleiben im Ordner `Data` neben dem Programm) und eine **selbstenthaltende Variante**, die die .NET-Runtime mitbringt.
- Neu: **winget-Manifeste** (mit der Prüfsumme des Installers erzeugt).
- Alle Formen baut `installer\build-dist.ps1`.

## 1.30

- Neu: **einstellbare RAW-Entwicklung** (Taste **D** oder Menü, nur bei RAW-Bildern): Weißabgleich (Standard oder wie von der Kamera aufgenommen), Farbtemperatur, Helligkeit in Blendenstufen, Behandlung der Lichter (abschneiden, aufhellen, mischen, rekonstruieren) und automatische Helligkeit. Das Bild wird bei jeder Reglerbewegung nach kurzer Pause neu entwickelt; Zoom und Ausschnitt bleiben. Die Einstellung gilt für alle RAW-Bilder, die Dateien bleiben unverändert.
- Die 16-Bit-Entwicklung mit LibRaw seit 1.23 bleibt. Eine echte HDR-Ausgabe ist mit der hier verwendeten WPF-Anzeige nicht möglich; HDR-Dateien (OpenEXR, Radiance) erscheinen weiterhin auf den normalen Bereich begrenzt.

## 1.29

- Neu: **Farbmanagement für die Anzeige.** LuxoraView rechnet das Bild vom eingebetteten ICC-Profil (ohne Profil: sRGB) in das Profil des Monitors um, auf dem das Fenster liegt. Dateien und Werkzeuge (Kopieren, Drucken, Bearbeiten) bleiben unverändert. In den Einstellungen abschaltbar („Farben mit dem Monitorprofil anzeigen“).
- Neu: **Histogramm- und Bildinfo-Panel** (Taste **I** oder Menü): Histogramm in Rot/Grün/Blau, Datei, Größe, Kamera, Belichtung, Objektiv, Monitorprofil und eine **Warnung bei abgeschnittenen Lichtern oder abgesoffenen Tiefen** (ab 0,5 % der Pixel).

## 1.28

- Neu: **Hilfe-Fenster (F1)** mit Kurzanleitung und Übersicht aller Tastenkürzel, in allen fünf Sprachen. Auch im Menü unter „Hilfe und Tastenkürzel …“.
- Neu: **kurze Einführung beim ersten Start** (vier Seiten); sie lässt sich im Hilfe-Fenster oder im Menü („Einführung zeigen“) erneut aufrufen.
- Neu: **Rechtsklick-Menü auf dem Bild** mit den wichtigsten Aktionen (Blättern, Einpassen, 100 %, Drehen, Diashow, Vergleichen, Aussortieren, Kopieren, Im Explorer zeigen, Bearbeiten, Vollbild, Hilfe, Menü).
- Neu: die **seitlichen Maustasten** (zurück/vor) blättern zum vorherigen/nächsten Bild.

## 1.27

- Große Ordner öffnen schneller: das gewählte Bild erscheint sofort, die Ordnerliste (Sortierung, Vorschauleiste) entsteht im Hintergrund.
- RAW-Dateien zeigen zuerst die eingebettete Kamera-Vorschau und werden durch die 16-Bit-Entwicklung mit LibRaw ersetzt, sobald sie fertig ist.
- Miniaturen-Zwischenspeicher auf der Platte (Einstellungen, Standard 300 MB, 0 = aus, Schaltfläche „Leeren“) für Bilder, die LuxoraView selbst dekodiert (RAW ohne Windows-Codec, WebP, PSD …). RAW-Miniaturen nutzen die eingebettete Vorschau statt des vollen Entwickelns.
- Weniger Arbeitsspeicher in riesigen Ordnern: Die Vorschauleiste gibt Miniaturen weit außerhalb des sichtbaren Bereichs frei.
- Eine Testliste für die Versionen 1.22 bis 1.27 liegt bei (`TESTLISTE.md`).

## 1.26

- Neu: **Bilder vergleichen.** Mit **C** erscheinen 2 bis 4 Bilder nebeneinander: entweder die Bilder, die Sie per **Strg+Klick** auf die Miniaturen markiert haben (ein Haken erscheint), oder das aktuelle Bild mit seinen Nachbarn.
- Zoom und Verschieben laufen auf Wunsch synchron und zeigen in jedem Bild denselben Ausschnitt, auch bei verschiedenen Auflösungen (**Z** schaltet zwischen synchron und getrennt um). Jedes Bild zeigt Größe, Dateigröße und Zoomstufe.
- **2/3/4** ändert die Anzahl, die Pfeiltasten wandern durch die Liste, **0** passt ein, **1** zeigt 100 %, **Enter** (oder Doppelklick auf einen Titel) öffnet das aktive Bild im Viewer.

## 1.25

- Diashow neu aufgebaut: Sie läuft in einem eigenen schwarzen Vollbildfenster auf einem Bildschirm Ihrer Wahl (zum Beispiel einem Beamer). Übergänge: Überblenden, Schieben, Zoom und Schwenk (Ken Burns) oder harter Schnitt.
- Wahlweise eingeblendet: Dateiname, Aufnahmedatum, Kamera mit Belichtung (Zeit, Blende, ISO, Brennweite) und ein Zähler.
- Eine kleine Leiste erscheint bei Mausbewegung: zurück, Pause, weiter, Sekunden pro Bild, Übergang, zufällige Reihenfolge, Wiederholen, Bildinfos. Tasten: Leertaste pausiert, Pfeile blättern, **T** Übergang, **S** Zufall, **L** Wiederholen, **I** Infos, **+/−** Sekunden. Die Medientasten (Wiedergabe/Pause, Weiter, Zurück, Stopp) funktionieren ebenfalls.
- Videos und animierte Dateien laufen bis zum Ende, erst dann kommt das nächste Bild. Am Ende wiederholt die Diashow oder hört auf, je nach Einstellung.
- Vor dem Start erscheint ein Einrichtungsdialog (**Umschalt+F5** öffnet ihn immer); „Nächstes Mal ohne diesen Dialog starten“ merkt sich Ihre Wahl. Alle Einstellungen werden gespeichert, auch die in der Leiste geänderten. Nach der Show macht der Viewer beim zuletzt gezeigten Bild weiter.

## 1.24

- RAW-Dateien werden jetzt immer mit LibRaw entwickelt (16 Bit, für jede Kamera dasselbe Ergebnis); der Windows-RAW-Codec ist nur noch Rückfall, wenn `libraw.dll` fehlt oder die Datei nicht lesen kann.

## 1.23

- RAW-Dateien, die mit LibRaw entwickelt werden, kommen jetzt mit 16 Bit je Kanal heraus (vorher 8). Verläufe in Himmel und Schatten zeigen keine Stufen mehr, die Bildinformation nennt „16 Bit/Kanal“. Nur bei Bildern über ca. 300 Megapixeln wird auf 8 Bit zurückgefallen. Das gilt überall dort, wo LibRaw zum Einsatz kommt, also wenn der Windows-RAW-Codec die Datei nicht öffnet.

## 1.22

- Sicherheit: ImageMagick liest eine Datei im Format ihrer Endung, statt es aus dem Inhalt zu erraten; Skriptformate (MVG, MSL, PostScript, SVG) unter fremder Endung werden abgelehnt. Ressourcengrenzen schützen vor Speicher-, Platten- und Pixelbomben.
- NuGet-Pakete sind fest eingetragen und aktualisiert: Magick.NET 15.1.1, FluentFTP 55.1.0, SSH.NET 2026.0.1, WebView2 1.0.4370.26, SharpVectors 1.8.6. Beim ersten Restore entsteht eine Lock-Datei.
- WebDAV mit Anmeldung nur noch über https://. Die Prüfung auf freie Namen landet nicht mehr bei „(99)“, wenn ein Server HEAD ablehnt.
- Browser-Player: Dateinamen werden maskiert (kein Einschleusen von Code über ein Apostroph), eigene Seite je Fenster, keine Weiternavigation.
- Animiertes PNG: Speicher wird wie bei den anderen animierten Formaten begrenzt.
- Drehen und Metadaten entfernen erhalten alle Seiten mehrseitiger TIFFs, behalten Dateiattribute und Erstelldatum und hinterlassen keine sichtbare Temp-Datei.
- Ordner-Upload schreibt in eine Teildatei und benennt am Ende um (keine halben Dateien in Sync-Ordnern nach einem Abbruch).
- Einstellungen werden atomar mit `.bak`-Kopie gespeichert; eine kaputte Datei wird beiseitegelegt statt überschrieben.
- E-Mail-Anhänge werden als Strom geschrieben (große Dateien füllen nicht mehr den Speicher); fehlerhafte JPEGs lösen beim Metadaten-Entfernen keine Fehler mehr aus.
- Single-Instance-Pipe: Zeit- und Größengrenze, eine Pipe je Windows-Sitzung. Der „Öffnen mit“-Dialog funktioniert mit Leerzeichen im Pfad. Die Deinstallation entfernt nur den eigenen Miniatur-Handler.
- Das Setup warnt, wenn die .NET-10-Desktop-Runtime nicht installiert werden konnte.
- Aussortieren: Die Vorschauleiste wird nicht mehr komplett neu aufgebaut (schnell in großen Ordnern); nur RAW+JPG-Paare und Sidecars wandern zusammen, ein gleichnamiger Export (PNG, TIFF …) bleibt liegen.
- Weitere Meldungen sind übersetzt.

## 1.21

- Neu: Aussortieren. **Entf** verschiebt das Bild samt gleichnamigen Dateien (RAW+JPG-Paar, XMP und andere Sidecars) in den Unterordner `_aussortiert` desselben Ordners und springt zum nächsten Bild. Nichts wird gelöscht oder überschrieben; bei gleichem Namen wird `_2`, `_3` … angehängt.
- **Strg+Z** nimmt das letzte Aussortieren zurück; im Menü gibt es „Aussortierte Bilder ansehen“ und, innerhalb von `_aussortiert`, „Zurückholen“.
- Fehlt die Schreibberechtigung für den Ordner, erscheint ein Hinweis und es wird nichts verschoben.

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
