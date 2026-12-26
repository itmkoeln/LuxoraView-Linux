# Change log

The version number follows the scheme *major.minor*: every feature and every delivery raises the minor version. It is set in `LuxoraView.csproj` (`<Version>`), in the installer (`AppVersion`) and shown in the “About LuxoraView” dialog. Versions up to 1.18 were counted retroactively from 1.0.

## 1.20

- Contact details added: website http://luxoraview.de and e-mail support@luxoraview.de (license agreement, website, imprint, privacy).

## 1.19

- License agreement and third-party licenses (ThirdPartyNotices) are shipped and shown in the setup; change log in German and English.
- New website with its own small CMS (German, English, French, Spanish, Italian).
- The version number now rises with every delivery.

## 1.18

- Filmstrip: clicking a thumbnail opens the image again.

## 1.17

- The window opens on the screen where Explorer was, also when another file is opened in a running instance.

## 1.16

- The About dialog lists all supported formats (including PSB, AI, PS, EMF/WMF, JXR, QOI, PCX, DPX, FITS, DICOM, animated HEIC, every LibRaw RAW) and “Print multiple images”.
- The Ghostscript note names PDF, AI, PS and EPS.

## 1.15

- New: **Print multiple images** (file menu). Any images of the folder, 1 to 35 per page as a contact sheet, page preview with paging, printer, paper and quality, optionally cropped and with file names.

## 1.14

- Many more formats: all RAW extensions read by LibRaw (3FR, IIQ, KDC, MRW, NRW, RWL, SR2, SRW …), TGA, DDS, EXR, HDR, JPEG 2000, PNM/PBM/PGM/PPM/PAM, PCX, SGI, QOI, XCF, DPX, FITS, DICOM and more, PSB, EMF/WMF, DIB/RLE/CUR.
- PDF, AI and PS (first page, via Ghostscript); JPEG XR via Windows.
- Animated HEIC/HEIF (image sequences, per-frame duration read from the file).

## 1.13

- Preloading of neighbouring images is adjustable: off, or 1, 2 or 3 images per side (Settings → Performance).

## 1.12

- Bottom area as before: controls on top, filmstrip below.

## 1.11

- New “About LuxoraView” dialog: logo, version, formats, features, components used with their licenses, open the license folder, copy version info.

## 1.10

- Image cache for the next three images on each side, including their thumbnails.

## 1.9

- Print dialog in the style of Windows Photo Viewer: preview, photo sizes, multiple prints.
- E-mail with attachment for classic Outlook (COM) and as an .eml draft.

## 1.8

- Installer: closes only running LuxoraView programs; locked files are replaced at the next restart.

## 1.7

- User interface in German, English, French, Spanish and Italian.

## 1.6

- Text recognition (OCR) in German, English, French, Spanish and Italian, also combined; the language packs can be installed.

## 1.5

- Higher-resolution zoom into vector formats.
- Only one program instance: the most recently opened file is always shown.
- GIF shows its first frame at once instead of “Loading”.

## 1.4

- Window mode: PNGs are scaled completely, semi-transparent window background, clipping in small windows fixed.
- Small images can be enlarged to the window size.

## 1.3

- Installer (Inno Setup) with components per file type, default association, .NET 10 Desktop Runtime, Ghostscript and the thumbnail provider.

## 1.2

- LibRaw 0.22.3 for proper RAW development.
- Ghostscript can be installed via winget.

## 1.1

- New formats and routes: PSD, RAW, Affinity preview, AVIF, EPS; SFTP with host-key pinning.
- Explorer thumbnails for PSD, RAW, Affinity and EPS.

## 1.0

- First complete version: viewer for JPG, PNG, GIF, WebP, APNG, TIFF, BMP, SVG and more, animated formats, filmstrip with auto-hide, semi-transparent full screen, mouse-wheel zoom and panning.
- Previous/next in Explorer order, rotate, remove metadata, print, scan, text recognition (OCR), redact, e-mail, upload (folder, UNC, WebDAV, FTPS), info bar, drag and drop, hardware acceleration/OpenCL, file-association tool.
