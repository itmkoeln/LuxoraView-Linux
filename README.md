# LuxoraView für Linux

**Dies ist die Linux-Version von LuxoraView** – ein schneller, moderner Fotoviewer im Stil von Picasa 3.9, portiert auf **Avalonia 11.3 / .NET 10** für **Linux (`x64` und `arm64`)**.

Nur der Viewer, ohne Bibliothek und ohne Bildbearbeitung (mit Übergabe an GIMP, Krita, darktable, RawTherapee oder einen frei wählbaren Editor).

> **Hinweis zur Codebasis:** Die Linux-Anwendung liegt unter `src/LuxoraView.Linux/` und der freedesktop-Thumbnailer unter `src/LuxoraView.Thumbnailer/`. Die ursprüngliche Windows-WPF-Referenz liegt unverändert unter `src/LuxoraView/` (plattformneutrale Kernmodule werden gemeinsam genutzt).

---

## Unterstützte Distributionen & Paketformate (`x64` & `arm64`)

Jedes Release unter [Releases](https://github.com/itmkoeln/LuxoraView-Linux/releases) wird automatisch für alle folgenden Systeme gebaut:

| Distribution / Format | Paketdatei | Installation |
|---|---|---|
| **Debian** (12 / 13) | `luxoraview-<ver>-debian-<arch>.deb` | `sudo apt install ./luxoraview-*-debian-*.deb` |
| **Ubuntu** (22.04 / 24.04+) | `luxoraview-<ver>-ubuntu-<arch>.deb` | `sudo apt install ./luxoraview-*-ubuntu-*.deb` |
| **Fedora** | `luxoraview-<ver>-fedora.<arch>.rpm` | `sudo dnf install ./luxoraview-*-fedora.*.rpm` |
| **Rocky Linux** (9 / 10 / RHEL) | `luxoraview-<ver>-rocky.<arch>.rpm` | `sudo dnf install ./luxoraview-*-rocky.*.rpm` |
| **openSUSE** (Leap / Tumbleweed) | `luxoraview-<ver>-opensuse.<arch>.rpm` | `sudo zypper install ./luxoraview-*-opensuse.*.rpm` |
| **Arch Linux & Manjaro** | `luxoraview-<ver>-arch-manjaro-<arch>.pkg.tar.zst` | `sudo pacman -U ./luxoraview-*-arch-manjaro-*.pkg.tar.zst` |
| **Flatpak** | `luxoraview-<ver>-<arch>.flatpak` | `flatpak install --user ./luxoraview-*.flatpak` |
| **Snap** | `luxoraview_<ver>_<arch>.snap` | `sudo snap install --dangerous ./luxoraview_*.snap` |
| **Tarball** (generisch) | `luxoraview-<ver>-linux-<arch>.tar.gz` | Entpacken nach `/usr` oder lokal starten |

Für Arch Linux / AUR liegen zusätzlich `packaging/arch/PKGBUILD` und `packaging/arch/PKGBUILD-bin` bei.

---

## Funktionen (Stand v1.33)

- **Breite Formatunterstützung:** JPEG, PNG, APNG, GIF, BMP, TIFF, ICO, WebP (auch animiert), AVIF, HEIC/HEIF (inkl. Bildsequenzen), JPEG XL, SVG (über Skia), PSD/PSB, Affinity-Vorschauen (`.afphoto`, `.afdesign`, `.afpub`), EPS/PDF/AI/PS (über Ghostscript) sowie Kamera-RAW (16-Bit-Entwicklung über LibRaw).
- **Schnelle Bedienung:** Mausrad-Zoom um den Zeiger, Pan, Doppelklick Einpassen ↔ 100 %, Vorschauleiste unten mit Auto-Fade, Platten-Miniaturencache (`~/.cache/LuxoraView/thumbs`), seitliche Maustasten, Rechtsklick-Kontextmenü.
- **Vollbild-Diashow (`F5` / `Umschalt+F5`):** Monitorwahl, Übergänge (Überblenden, Schieben, Ken Burns, Schnitt), EXIF-/Info-Overlays, Auto-Fade-Leiste.
- **Bilder vergleichen (`C`):** 2 bis 4 Bilder nebeneinander (`Strg+Klick`-Auswahl oder Nachbarn) mit synchronem Zoom & Pan (`Z`).
- **Aussortieren (`Entf` / `Strg+Z`):** Verschiebt Bild samt RAW+JPG-Paar und Sidecars in `_aussortiert` (nichts wird gelöscht), jederzeit rückgängig machbar.
- **Farbmanagement & Info-Panel (`I`):** Monitor-ICC-Profil (`colormgr` / X11 `_ICC_PROFILE`), RGB-Histogramm, EXIF/Objektiv und Clipping-Warnung für Lichter & Tiefen.
- **Einstellbare RAW-Entwicklung (`D`):** Weißabgleich, Farbtemperatur, Belichtung (EV), Lichter-Behandlung, Auto-Helligkeit mit Live-Neuentwicklung.
- **HDR-Ansicht (`H`):** Lineare LibRaw-Entwicklung mit weichem Tone-Mapping, Belichtungs- und SDR-Weißpegel-Regelung.
- **Werkzeuge:** Drucken & Kontaktabzug über CUPS + PDF-Export, Scannen (SANE), OCR & Schwärzen (Tesseract), Metadaten verlustfrei entfernen, E-Mail-Übergabe (`xdg-email`/Thunderbird/Evolution), Upload (Ordner, WebDAV, FTPS, SFTP mit `libsecret`-Schlüsselbund), Dateizuordnungen (`xdg-mime`), Hilfe (`F1`) & Erststart-Einführung in 5 Sprachen (DE, EN, FR, ES, IT).
- **Dateimanager-Miniaturen:** Enthält den freedesktop-Thumbnailer `luxoraview-thumbnailer` für PSD/PSB, RAW, Affinity und EPS (in nativen Paketen automatisch registriert).

---

## Selbst bauen

### Voraussetzungen
- **.NET 10 SDK**
- Optional unter Linux: `librsvg2-bin` (oder ImageMagick) für PNG-Icons, `nfpm` für `.deb`/`.rpm`/`.pkg.tar.zst`, `flatpak-builder` für Flatpak, `snapcraft` für Snap.

### Kompilieren & Paketieren
```bash
# Nur bauen
dotnet build LuxoraView.Linux.sln

# Staging + alle nativen Distro-Pakete (Debian, Ubuntu, Fedora, Rocky, openSUSE, Arch/Manjaro) + Tarball
./packaging/build.sh --arch x64 --tarball --package

# Mit automatischem Git-Tag & Push (löst GitHub Actions Release für alle Formate aus)
./packaging/build.sh --arch x64 --version 1.34.0 --push-tag
```

Weitere Details zu Flatpak, Snap, Arch-`PKGBUILD` und den Sandbox-Hinweisen stehen in [packaging/README.md](packaging/README.md).

## Lizenz & Änderungsprotokoll

- **Lizenz:** Freeware ([Lizenz.de.txt](installer/license/Lizenz.de.txt), [License.en.txt](installer/license/License.en.txt), Drittanbieter-Lizenzen in [ThirdPartyNotices.txt](installer/license/ThirdPartyNotices.txt)).
- **Änderungsprotokoll:** [CHANGELOG.de.md](CHANGELOG.de.md) / [CHANGELOG.md](CHANGELOG.md).
