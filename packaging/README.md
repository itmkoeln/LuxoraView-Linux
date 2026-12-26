# LuxoraView für Linux – Paketierung & Build-Anleitung

Dieses Verzeichnis enthält alle Dateien für die Desktop-Integration, den freedesktop-Thumbnailer sowie den Bau von Paketen für **Debian/Ubuntu (`.deb`)**, **Fedora/openSUSE/RHEL (`.rpm`)**, **Arch Linux (`.pkg.tar.zst` & AUR `PKGBUILD`)**, **Flatpak** und **Snap**.

## Übersicht der Verzeichnisse

| Pfad | Inhalt |
|---|---|
| `src/LuxoraView.Thumbnailer/` | Plattformunabhängiger freedesktop-Thumbnailer (`luxoraview-thumbnailer`) für PSD/PSB, Kamera-RAW, Affinity und EPS |
| `packaging/common/` | `.desktop`, AppStream `metainfo.xml`, `luxoraview.thumbnailer`, Shared-MIME-XML (Affinity/PSB) und Icons |
| `packaging/build.sh` | Linux-/CI-Build-Skript (`dotnet publish` + FHS-Staging + optional Tarball & nfpm) |
| `packaging/build.ps1` | Windows-Hilfsskript (nur `dotnet publish` + FHS-Staging; Paketbau benötigt Linux) |
| `packaging/nfpm/` | `nfpm.yaml` + `postinstall.sh`/`postremove.sh` für `.deb`, `.rpm` und `.pkg.tar.zst` |
| `packaging/arch/` | `PKGBUILD` (Quellcode-Build) und `PKGBUILD-bin` (Release-Tarball) für AUR |
| `packaging/flatpak/` | `io.luxoraview.LuxoraView.yml` (Flatpak-Manifest) |
| `packaging/snap/` | `snapcraft.yaml` (Snap, `core24`, `strict`) |
| `.github/workflows/linux-packages.yml` | GitHub-Actions-Pipeline (Matrix `x64`/`arm64`) |

---

## Voraussetzungen (Linux-Build-Host)

- **.NET 10 SDK** (`dotnet --version` ≥ 10.0)
- Optional für vollständige PNG-Icon-Größen (`16..512`): `librsvg2-bin` (`rsvg-convert`) oder `imagemagick` (`magick`)
- Für `.deb`, `.rpm`, `.pkg.tar.zst`: **[nfpm](https://nfpm.goreleaser.com/)** (v2.35+)
- Für Flatpak: `flatpak`, `flatpak-builder` sowie Runtime/SDK `org.freedesktop.Platform//24.08` & `org.freedesktop.Sdk//24.08`
- Für Snap: `snapcraft` (mit LXD oder Multipass)

---

## 1. Publish & FHS-Staging

### Unter Linux (empfohlen)

```bash
chmod +x packaging/build.sh

# Einzelne Architektur (x64 oder arm64):
./packaging/build.sh --arch x64 --version 1.20.0

# Beide Architekturen inkl. Release-Tarballs:
./packaging/build.sh --arch all --version 1.20.0 --tarball
```

Optionales Flag `--r2r` aktiviert ReadyToRun (schnellerer Start, etwas größere Binärdateien). Das Staging liegt danach unter `packaging/out/stage-x64/` bzw. `packaging/out/stage-arm64/` im FHS-Layout:

- `/usr/lib/luxoraview/` – App + Thumbnailer (gemeinsame .NET-10-Laufzeit)
- `/usr/bin/luxoraview`, `/usr/bin/luxoraview-thumbnailer` – Symlinks
- `/usr/share/applications/io.luxoraview.LuxoraView.desktop`
- `/usr/share/metainfo/io.luxoraview.LuxoraView.metainfo.xml`
- `/usr/share/icons/hicolor/{scalable,16x16..512x512}/apps/io.luxoraview.LuxoraView.{svg,png}`
- `/usr/share/thumbnailers/luxoraview.thumbnailer`
- `/usr/share/mime/packages/io.luxoraview.LuxoraView.xml`
- `/usr/share/licenses/luxoraview/` (`Lizenz.de.txt`, `License.en.txt`, `ThirdPartyNotices.txt`, `LibRaw/*`)

### Unter Windows (nur Publish + Staging)

```powershell
.\packaging\build.ps1 -Arch x64 -Version 1.20.0
```

Der eigentliche Paketbau (`.deb`, `.rpm`, Arch, Flatpak, Snap) muss unter Linux (z. B. WSL2, Container oder GitHub Actions) erfolgen.

---

## 2. `.deb`, `.rpm` und Arch `.pkg.tar.zst` (nfpm)

Direkt über `build.sh`:

```bash
./packaging/build.sh --arch x64 --version 1.20.0 --package
```

Oder manuell mit `nfpm`:

```bash
mkdir -p packaging/out/packages
VERSION=1.20.0 ARCH=amd64 STAGE_DIR=packaging/out/stage-x64 \
  nfpm package --config packaging/nfpm/nfpm.yaml --packager deb --target packaging/out/packages/

VERSION=1.20.0 ARCH=amd64 STAGE_DIR=packaging/out/stage-x64 \
  nfpm package --config packaging/nfpm/nfpm.yaml --packager rpm --target packaging/out/packages/

VERSION=1.20.0 ARCH=amd64 STAGE_DIR=packaging/out/stage-x64 \
  nfpm package --config packaging/nfpm/nfpm.yaml --packager archlinux --target packaging/out/packages/
```

Für ARM64 entsprechend `ARCH=arm64` und `STAGE_DIR=packaging/out/stage-arm64` setzen.

---

## 3. Arch Linux (AUR `PKGBUILD`)

Es liegen zwei Varianten unter `packaging/arch/` bereit:

- `PKGBUILD`: baut direkt aus dem Quell-Tarball (benötigt `dotnet-sdk>=10.0` und `librsvg`).
- `PKGBUILD-bin`: nutzt den vorab gebauten Release-Tarball `luxoraview-1.20.0-linux-{x64,arm64}.tar.gz` (empfohlen für proprietäre Freeware-Releases auf AUR als `luxoraview-bin`).

Vor jeder Veröffentlichung im AUR die Checksums aktualisieren und `.SRCINFO` neu generieren:

```bash
cd packaging/arch
updpkgsums                  # aus pacman-contrib
makepkg --printsrcinfo > .SRCINFO
makepkg -si                 # lokal testen
```

---

## 4. Flatpak

Zuerst das Staging für die Zielarchitektur erstellen (`./packaging/build.sh --arch x64`), dann:

```bash
flatpak-builder --force-clean \
  --repo=packaging/out/flatpak-repo \
  packaging/out/flatpak-build \
  packaging/flatpak/io.luxoraview.LuxoraView.yml

flatpak build-bundle \
  packaging/out/flatpak-repo \
  packaging/out/packages/luxoraview-1.20.0-x86_64.flatpak \
  io.luxoraview.LuxoraView
```

> **Hinweis vor Produktiv-Builds / Flathub:**
> 1. In `packaging/flatpak/io.luxoraview.LuxoraView.yml` die `sha256`-Prüfsummen von `libraw`, `ghostscript`, `leptonica`, `tesseract` und `tessdata` (`deu`/`eng`) verifizieren.
> 2. Platzhalter-Screenshots in `packaging/common/io.luxoraview.LuxoraView.metainfo.xml` durch echte Linux-Screenshots ersetzen.
> 3. Für einen reinen Offline-Quellcode-Build `flatpak-dotnet-generator.py` verwenden, um `nuget-sources.json` zu erzeugen, und `org.freedesktop.Sdk.Extension.dotnet10` aktivieren.

---

## 5. Snap

```bash
./packaging/build.sh --arch x64 --version 1.20.0
mkdir -p snap
cp packaging/snap/snapcraft.yaml snap/snapcraft.yaml
snapcraft pack
```

Nach lokaler Installation (`sudo snap install --dangerous luxoraview_1.20.0_amd64.snap`) können optionale Schnittstellen verbunden werden:

```bash
sudo snap connect luxoraview:removable-media
sudo snap connect luxoraview:password-manager-service
sudo snap connect luxoraview:cups
```

---

## Einschränkungen je Paketformat (Sandbox)

| Funktion | `.deb` / `.rpm` / Arch | Flatpak | Snap (`strict`) |
|---|---|---|---|
| **Dateimanager-Thumbnailer** (`luxoraview-thumbnailer`) | Vollständig unterstützt (`/usr/share/thumbnailers`) | **Nicht systemweit nutzbar** (Flatpak exportiert keine Thumbnailer an den Host-Dateimanager) | **Nicht systemweit nutzbar** (strikte Snap-Sandbox) |
| **Beliebige Ordner & Drehung speichern** | Vollständig | Über `--filesystem=home` möglich; externe Laufwerke benötigen `--filesystem=host:ro` oder Flatseal | `home`-Plug aktiv; Wechselmedien über `removable-media`-Plug |
| **Externe Editoren (GIMP, Affinity …)** | Direkt startbar | Nur über XDG-Portal („Öffnen mit“) oder optional `--talk-name=org.freedesktop.Flatpak` (`flatpak-spawn --host`, auf Flathub unzulässig) | Nur über XDG-Portal |
| **EPS/PDF (Ghostscript) & OCR (Tesseract)** | Über Systempakete (`Recommends`/`optdepends`) | Als Module direkt im Flatpak gebündelt | Als `stage-packages` direkt im Snap gebündelt |
| **Scannen (SANE)** | Über System-`sane-utils` | Im Standard ohne USB/Host-SANE eingeschränkt | `sane-utils` im Snap, USB-Gerätezugriff in `strict` eingeschränkt |
| **Drucken (CUPS)** | System-CUPS | Über `--socket=cups` / Print-Portal | Über `cups`-Plug |
| **Schlüsselbund (Upload-Passwörter)** | `libsecret` | Über `--talk-name=org.freedesktop.secrets` | Über `password-manager-service`-Plug |
