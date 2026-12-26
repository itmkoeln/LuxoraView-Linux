# Change log

The version number follows the scheme *major.minor*: every feature and every delivery raises the minor version. It is set in `LuxoraView.csproj` (`<Version>`), in the installer (`AppVersion`) and shown in the “About LuxoraView” dialog. Versions up to 1.18 were counted retroactively from 1.0.

## 1.33

- Fix: compile errors in the HDR view (1.32) and the histogram/RAW panels (1.29, 1.30).

## 1.32

- New: **HDR view** (key **H** or menu): its own window with a Direct3D 11 renderer and a 16-bit floating-point scRGB swap chain. With Windows HDR switched on, brightness above SDR white is shown; on SDR monitors the image is mapped softly into the normal range. Mouse wheel zooms, drag moves, arrow keys change the image, Up/Down change the exposure, **[** and **]** set the SDR white level, **0** fits, **1** shows 100 %, **F11** full screen, **Esc** returns.
- RAW images are developed **linearly** with LibRaw for this view, so highlights keep their headroom. Other formats are shown from their normal decoding (SDR white).
- Limits: OpenEXR and Radiance files are still read in the normal value range, ICC profiles are not applied in this view, HDR-HEIC/AVIF gain maps are not evaluated yet. Needs the new NuGet packages Vortice.Direct3D11 and Vortice.DXGI.

## 1.31

- New: **installer for just you, without administrator rights.** At the start Setup asks whether to install for all users or only for the current user (also `/CURRENTUSER` on the command line). Explorer thumbnails need the all-users installation.
- New: **portable ZIP** (settings, thumbnail cache and colour profiles stay in a `Data` folder next to the program) and a **self-contained variant** that brings the .NET runtime with it.
- New: **winget manifests** (generated with the checksum of the installer).
- All forms are built with `installer\build-dist.ps1`.

## 1.30

- New: **adjustable RAW development** (key **D** or menu, RAW images only): white balance (default or as shot by the camera), colour temperature, brightness in EV, highlight handling (clip, unclip, blend, reconstruct) and automatic brightness. The image is developed again with a short delay while you move a slider; zoom and view stay. The setting applies to all RAW images, files are not changed.
- The 16-bit LibRaw development from 1.23 stays. A true HDR output is not possible with the WPF display used here; HDR files (OpenEXR, Radiance) are still shown clipped to the normal range.

## 1.29

- New: **colour management for display.** LuxoraView converts the image from its embedded ICC profile (without one: sRGB) to the profile of the monitor the window is on. Files and tools (copy, print, edit) are not changed. Can be switched off in the settings (“Show colors using the monitor profile”).
- New: **histogram and image info panel** (key **I**, or menu): red/green/blue histogram, file, size, camera, exposure, lens, monitor profile, and a **warning for clipped highlights or crushed shadows** (from 0.5 % of the pixels).

## 1.28

- New: **help window (F1)** with a quick guide and an overview of all keyboard shortcuts, in all five languages. Also in the menu under “Help and shortcuts …”.
- New: **short introduction on first start** (four pages); it can be shown again from the help window or the menu (“Show introduction”).
- New: **right-click menu on the image** with the most important actions (browse, fit, 100 %, rotate, slideshow, compare, cull, copy, show in Explorer, edit, full screen, help, menu).
- New: the **side mouse buttons** (back/forward) browse to the previous/next image.

## 1.27

- Large folders open faster: the chosen image appears immediately, the folder list (sorting, filmstrip) is built in the background.
- RAW files first show the embedded camera preview and are replaced by the 16-bit LibRaw development as soon as it is ready.
- Thumbnail cache on disk (Settings, default 300 MB, 0 = off, “Clear” button) for images LuxoraView decodes itself (RAW without a Windows codec, WebP, PSD …). RAW thumbnails use the embedded preview instead of a full development.
- Less memory in huge folders: the filmstrip releases thumbnails far outside the visible area.
- A test checklist for versions 1.22 to 1.27 is included (`TESTLISTE.md`).

## 1.26

- New: **compare images.** Press **C** to see 2 to 4 images side by side: either the images you marked with **Ctrl+click** on the thumbnails (a check mark appears), or the current image with its neighbours.
- Zoom and panning can run in sync, showing the same part of every image even at different resolutions (**Z** switches between synchronized and separate). Each image shows its size, file size and zoom level.
- **2/3/4** changes the number of images, the arrow keys move through the list, **0** fits, **1** shows 100 %, **Enter** (or a double click on a title) opens the active image in the viewer.

## 1.25

- Slideshow rebuilt: it runs in its own black full-screen window on a display of your choice (for example a projector). Transitions: cross-fade, slide, zoom and pan (Ken Burns) or hard cut.
- Optional overlays: file name, date taken, camera with exposure (time, aperture, ISO, focal length) and a counter.
- A small control bar appears when the mouse moves: back, pause, next, seconds per image, transition, random order, repeat, image info. Keys: Space pauses, arrows move, **T** transition, **S** random order, **L** repeat, **I** info, **+/−** seconds. The media keys (play/pause, next, previous, stop) work too.
- Videos and animated files play to the end before the next image comes. At the end the slideshow repeats or stops, as you set it.
- A setup dialog appears before the start (**Shift+F5** always opens it); “Next time start without this dialog” remembers your choice. All settings are saved, also those changed in the control bar. After the show, the viewer continues at the last image shown.

## 1.24

- RAW files are now always developed with LibRaw (16 bit, the same result for every camera); the Windows RAW codec is only the fallback if `libraw.dll` is missing or cannot read the file.

## 1.23

- RAW files developed with LibRaw now come out with 16 bits per channel (previously 8). Gradients in skies and shadows no longer show banding, and the image information shows “16 bit/channel”. Only for images above about 300 megapixels does it fall back to 8 bit. This applies where LibRaw is used, that is when the Windows RAW codec does not open the file.

## 1.22

- Security: ImageMagick now reads a file in the format given by its extension instead of guessing from the content; script formats (MVG, MSL, PostScript, SVG) under a foreign extension are rejected. Resource limits protect against memory, disk and pixel bombs.
- NuGet packages are pinned to exact versions and updated: Magick.NET 15.1.1, FluentFTP 55.1.0, SSH.NET 2026.0.1, WebView2 1.0.4370.26, SharpVectors 1.8.6. A lock file is created on the first restore.
- WebDAV with a login is only allowed over https://. The free-name check no longer ends up at “(99)” when a server rejects HEAD requests.
- The browser player escapes file names (no code injection through an apostrophe), uses its own page per window and does not navigate away.
- Animated PNG: memory is limited like for the other animated formats.
- Rotating and removing metadata keep all pages of multi-page TIFFs, preserve file attributes and creation date and leave no visible temp file behind.
- Folder upload writes to a temporary file and renames it at the end (no half files in sync folders after a cancel).
- Settings are saved atomically with a `.bak` copy; a broken file is set aside instead of being overwritten.
- E-mail attachments are written as a stream (large files no longer fill the memory); malformed JPEGs no longer cause errors when metadata is removed.
- Single-instance pipe: time and size limit, one pipe per Windows session. The “Open with” dialog works with spaces in the path. Uninstalling removes only our own thumbnail handler.
- Setup warns if the .NET 10 Desktop Runtime could not be installed.
- Culling: the filmstrip is no longer rebuilt completely (fast in large folders); only RAW+JPG pairs and sidecars move together, an export with the same name (PNG, TIFF …) stays.
- More messages are translated.

## 1.21

- New: culling. **Del** moves the image together with files of the same name (RAW+JPG pair, XMP and other sidecars) into the subfolder `_aussortiert` of the same folder and jumps to the next image. Nothing is deleted or overwritten; a name clash gets `_2`, `_3` …
- **Ctrl+Z** undoes the last culling; the menu offers “View set-aside images” and, inside `_aussortiert`, “Restore”.
- Without write permission for the folder, a message says so and nothing is moved.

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
