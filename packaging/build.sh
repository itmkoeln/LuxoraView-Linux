#!/usr/bin/env bash
# LuxoraView für Linux – Build-, Staging- und Paket-Skript (Debian, Ubuntu, Fedora, Rocky Linux, openSUSE, Arch Linux & Manjaro)
# Verwendung:
#   ./packaging/build.sh [--arch x64|arm64|all] [--version 1.20.0] [--r2r] [--no-restore] [--tarball] [--package] [--push-tag]
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APP_CSPROJ="$ROOT_DIR/src/LuxoraView.Linux/LuxoraView.Linux.csproj"
DEFAULT_VERSION="$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' "$APP_CSPROJ" | head -n1)"
VERSION="${VERSION:-${DEFAULT_VERSION:-1.20.0}}"
ARCH_ARG="x64"
READY_TO_RUN="false"
NO_RESTORE="false"
MAKE_TARBALL="false"
MAKE_PACKAGES="false"
PUSH_TAG="false"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --arch)        ARCH_ARG="$2"; shift 2 ;;
    --version)     VERSION="$2"; shift 2 ;;
    --r2r)         READY_TO_RUN="true"; shift ;;
    --no-restore)  NO_RESTORE="true"; shift ;;
    --tarball)     MAKE_TARBALL="true"; shift ;;
    --package)     MAKE_PACKAGES="true"; shift ;;
    --push-tag)    PUSH_TAG="true"; shift ;;
    -h|--help)
      echo "Verwendung: $0 [--arch x64|arm64|all] [--version 1.20.0] [--r2r] [--no-restore] [--tarball] [--package] [--push-tag]"
      exit 0
      ;;
    *)
      echo "Unbekannte Option: $1" >&2
      exit 2
      ;;
  esac
done

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

APP_CSPROJ="$ROOT_DIR/src/LuxoraView.Linux/LuxoraView.Linux.csproj"
THUMB_CSPROJ="$ROOT_DIR/src/LuxoraView.Thumbnailer/LuxoraView.Thumbnailer.csproj"
COMMON_DIR="$ROOT_DIR/packaging/common"
OUT_DIR="$ROOT_DIR/packaging/out"

generate_icons() {
  local icon_root="$1"
  local svg_src="$COMMON_DIR/icons/hicolor/scalable/apps/io.luxoraview.LuxoraView.svg"

  mkdir -p "$icon_root/scalable/apps"
  cp -f "$svg_src" "$icon_root/scalable/apps/io.luxoraview.LuxoraView.svg"

  local sizes=(16 24 32 48 64 128 256 512)
  if command -v rsvg-convert >/dev/null 2>&1; then
    echo "  -> Erzeuge PNG-Icons (16..512) mit rsvg-convert ..."
    for s in "${sizes[@]}"; do
      mkdir -p "$icon_root/${s}x${s}/apps"
      rsvg-convert -w "$s" -h "$s" "$svg_src" -o "$icon_root/${s}x${s}/apps/io.luxoraview.LuxoraView.png"
    done
  elif command -v magick >/dev/null 2>&1; then
    echo "  -> Erzeuge PNG-Icons (16..512) mit ImageMagick (magick) ..."
    for s in "${sizes[@]}"; do
      mkdir -p "$icon_root/${s}x${s}/apps"
      magick -background none "$svg_src" -resize "${s}x${s}" "$icon_root/${s}x${s}/apps/io.luxoraview.LuxoraView.png"
    done
  else
    echo "  -> Hinweis: weder rsvg-convert noch magick gefunden – nutze vorhandene PNGs (64, 512) + SVG."
    for s in 64 512; do
      if [[ -f "$COMMON_DIR/icons/hicolor/${s}x${s}/apps/io.luxoraview.LuxoraView.png" ]]; then
        mkdir -p "$icon_root/${s}x${s}/apps"
        cp -f "$COMMON_DIR/icons/hicolor/${s}x${s}/apps/io.luxoraview.LuxoraView.png" \
              "$icon_root/${s}x${s}/apps/io.luxoraview.LuxoraView.png"
      fi
    done
  fi
}

build_arch() {
  local arch="$1"
  local rid="linux-$arch"
  local nfpm_arch
  case "$arch" in
    x64)   nfpm_arch="amd64" ;;
    arm64) nfpm_arch="arm64" ;;
    *) echo "Nicht unterstützte Architektur: $arch" >&2; exit 2 ;;
  esac

  local stage_dir="$OUT_DIR/stage-$arch"
  local app_dir="$stage_dir/usr/lib/luxoraview"
  local thumb_tmp="$OUT_DIR/tmp-thumb-$arch"

  echo "=== Baue LuxoraView $VERSION für $rid ==="
  rm -rf "$stage_dir" "$thumb_tmp"
  mkdir -p \
    "$app_dir" \
    "$stage_dir/usr/bin" \
    "$stage_dir/usr/share/applications" \
    "$stage_dir/usr/share/metainfo" \
    "$stage_dir/usr/share/icons/hicolor" \
    "$stage_dir/usr/share/thumbnailers" \
    "$stage_dir/usr/share/mime/packages" \
    "$stage_dir/usr/share/licenses/luxoraview/LibRaw"

  local restore_flag=()
  if [[ "$NO_RESTORE" == "true" ]]; then
    restore_flag+=(--no-restore)
  fi

  local publish_args=(
    -c Release
    -r "$rid"
    --self-contained true
    -p:PublishSingleFile=false
    -p:PublishTrimmed=false
    -p:PublishReadyToRun="$READY_TO_RUN"
    -p:DebugType=none
    -p:DebugSymbols=false
    -p:Version="$VERSION"
  )

  echo "  -> dotnet publish LuxoraView.Linux ($rid) ..."
  dotnet publish "$APP_CSPROJ" "${restore_flag[@]}" "${publish_args[@]}" -o "$app_dir"

  echo "  -> dotnet publish LuxoraView.Thumbnailer ($rid) ..."
  dotnet publish "$THUMB_CSPROJ" "${restore_flag[@]}" "${publish_args[@]}" -o "$thumb_tmp"

  # Gemeinsame .NET-Runtime nutzen: fehlende Dateien + Thumbnailer-Artefakte in /usr/lib/luxoraview übernehmen
  cp -rn "$thumb_tmp"/* "$app_dir"/ 2>/dev/null || true
  cp -f "$thumb_tmp"/luxoraview-thumbnailer* "$app_dir"/
  rm -rf "$thumb_tmp"

  chmod 755 "$app_dir/luxoraview" "$app_dir/luxoraview-thumbnailer"

  # Symlinks in /usr/bin
  ln -sf ../lib/luxoraview/luxoraview "$stage_dir/usr/bin/luxoraview"
  ln -sf ../lib/luxoraview/luxoraview-thumbnailer "$stage_dir/usr/bin/luxoraview-thumbnailer"

  # Desktop-Integration
  cp -f "$COMMON_DIR/io.luxoraview.LuxoraView.desktop" "$stage_dir/usr/share/applications/"
  cp -f "$COMMON_DIR/io.luxoraview.LuxoraView.metainfo.xml" "$stage_dir/usr/share/metainfo/"
  cp -f "$COMMON_DIR/luxoraview.thumbnailer" "$stage_dir/usr/share/thumbnailers/"
  cp -f "$COMMON_DIR/io.luxoraview.LuxoraView.xml" "$stage_dir/usr/share/mime/packages/"

  # Icons
  generate_icons "$stage_dir/usr/share/icons/hicolor"

  # Lizenzen
  [[ -f "$ROOT_DIR/LICENSE" ]] && cp -f "$ROOT_DIR/LICENSE" "$stage_dir/usr/share/licenses/luxoraview/LICENSE"
  cp -f "$ROOT_DIR/installer/license/"*.txt "$stage_dir/usr/share/licenses/luxoraview/"
  cp -f "$ROOT_DIR/third_party/LibRaw/"* "$stage_dir/usr/share/licenses/luxoraview/LibRaw/"
  ln -sf ../../share/licenses/luxoraview "$app_dir/licenses"

  echo "  -> Staging fertig: $stage_dir"

  if [[ "$MAKE_TARBALL" == "true" ]]; then
    local tarball="$OUT_DIR/luxoraview-${VERSION}-linux-${arch}.tar.gz"
    echo "  -> Erzeuge Release-Tarball: $tarball"
    tar -C "$stage_dir" -czf "$tarball" usr
  fi

  if [[ "$MAKE_PACKAGES" == "true" ]]; then
    if ! command -v nfpm >/dev/null 2>&1; then
      echo "FEHLER: nfpm ist nicht installiert (https://nfpm.goreleaser.com/)." >&2
      exit 1
    fi
    mkdir -p "$OUT_DIR/packages"
    local rpm_arch
    case "$arch" in
      x64)   rpm_arch="x86_64" ;;
      arm64) rpm_arch="aarch64" ;;
    esac

    build_nfpm_distro() {
      local distro="$1"
      local fmt="$2"
      local target_file="$3"
      local nfpm_cfg="$OUT_DIR/nfpm-${distro}-${arch}.yaml"
      {
        sed -e "s|\${VERSION}|${VERSION}|g" \
            -e "s|\${ARCH}|${nfpm_arch}|g" \
            -e "s|\${STAGE_DIR}|${stage_dir}|g" \
            "$ROOT_DIR/packaging/nfpm/nfpm.yaml"
        echo ""
        cat "$ROOT_DIR/packaging/nfpm/distro-${distro}.yaml"
      } > "$nfpm_cfg"
      echo "  -> Erzeuge ${distro} (${fmt}, ${nfpm_arch}) -> $(basename "$target_file") ..."
      nfpm package \
        --config "$nfpm_cfg" \
        --packager "$fmt" \
        --target "$target_file"
    }

    build_nfpm_distro debian       deb       "$OUT_DIR/packages/luxoraview-${VERSION}-debian-${nfpm_arch}.deb"
    build_nfpm_distro ubuntu       deb       "$OUT_DIR/packages/luxoraview-${VERSION}-ubuntu-${nfpm_arch}.deb"
    build_nfpm_distro fedora       rpm       "$OUT_DIR/packages/luxoraview-${VERSION}-fedora.${rpm_arch}.rpm"
    build_nfpm_distro rocky        rpm       "$OUT_DIR/packages/luxoraview-${VERSION}-rocky.${rpm_arch}.rpm"
    build_nfpm_distro opensuse     rpm       "$OUT_DIR/packages/luxoraview-${VERSION}-opensuse.${rpm_arch}.rpm"
    build_nfpm_distro arch-manjaro archlinux "$OUT_DIR/packages/luxoraview-${VERSION}-arch-manjaro-${rpm_arch}.pkg.tar.zst"
  fi
}

case "$ARCH_ARG" in
  x64)   build_arch x64 ;;
  arm64) build_arch arm64 ;;
  all)   build_arch x64; build_arch arm64 ;;
  *) echo "Ungültige Architektur: $ARCH_ARG (erwartet: x64, arm64, all)" >&2; exit 2 ;;
esac

if [[ "$PUSH_TAG" == "true" ]]; then
  TAG="v${VERSION}"
  echo "=== Synchronisiere Version ${VERSION}, erstelle Tag ${TAG} und pushe ==="
  sed -i "s|<Version>[^<]*</Version>|<Version>${VERSION}</Version>|" "$APP_CSPROJ"
  [[ -f "$ROOT_DIR/packaging/snap/snapcraft.yaml" ]] && \
    sed -i "s|^version: .*|version: '${VERSION}'|" "$ROOT_DIR/packaging/snap/snapcraft.yaml"
  for f in "$ROOT_DIR/packaging/arch/PKGBUILD" "$ROOT_DIR/packaging/arch/PKGBUILD-bin"; do
    [[ -f "$f" ]] && sed -i "s|^pkgver=.*|pkgver=${VERSION}|" "$f"
  done

  (
    cd "$ROOT_DIR"
    if [[ -n "$(git status --porcelain)" ]]; then
      git add -A
      git commit -m "Release ${TAG}"
    fi
    if ! git rev-parse -q --verify "refs/tags/${TAG}" >/dev/null 2>&1; then
      git tag -a "${TAG}" -m "LuxoraView ${VERSION} for Linux"
    else
      echo "  -> Tag ${TAG} existiert bereits lokal."
    fi
    git push origin HEAD "${TAG}"
  )
fi

echo "=== Fertig ==="
