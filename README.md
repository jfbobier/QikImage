<p align="center"><img src="brand/photo.png" width="88" alt=""></p>

# QikImage

**View, convert, organize.** A keyboard-first image viewer for 64-bit Windows 11. Open a file and press Space to go through the folder. There is no catalog, thumbnail cache, or video player.

[Download the latest release](https://github.com/jfbobier/QikImage/releases/latest)

## Install

Run the x64 setup executable to install in Program Files for all users. Setup adds a Start menu shortcut and registers image types with Open with and Default Apps. On the last page, choose the extensions you want Windows to open with QikImage. You can also use **Help → Default apps**. Uninstall from Windows Settings. The portable ZIP runs from an extracted folder without registration. Keep the DLL, configuration file and language folders next to the EXE.

The Windows builds are unsigned. Windows may display a publisher warning. Compare the SHA-256 digest with the release checksums before installing.

## Using QikImage

| Action | Control |
| --- | --- |
| Open a photo | Drop a file, use Ctrl+O or pass its path on the command line |
| Next or previous | Space or Right, Left or Backspace |
| Full screen | Enter or F11, Esc to leave |
| Select and crop | Drag a rectangle, then click inside or press C or Ctrl+Y |
| Cancel selection or undo last edit | Esc or Ctrl+Z |
| Zoom or pan | Mouse wheel or +/−, drag with the right or middle button |
| Actual pixels or fit without upscaling | 1 or F |
| Resize with Lanczos 3 | Ctrl+R |
| Convert or save an edit | Ctrl+S opens Save as |
| Batch export | B |
| Print | Ctrl+P |
| Move the file to the Recycle Bin | Delete on a supported local fixed drive |
| Lossless rotation | Image → Lossless rotation → +90°, +180° or +270° |

The status bar uses zero-based image coordinates and shows selection width and height in pixels. The Language menu switches between English, French, Spanish, Portuguese and Simplified Chinese. English is the initial language.

When you open a file from Explorer or the command line, a worker decodes the image while the main thread builds the window. The viewer can display the photo while it scans the folder in the background. Each menu loads its commands the first time you open it.

## Display acceleration

The first frame uses the CPU. After displaying a photo of at least one megapixel, QikImage starts hardware graphics in the background. Zooming a smaller photo can also start it. You can keep browsing during setup. Once ready, Direct2D accelerates scaled opaque photos, including subsequent files opened with Space, panning and resizing the window. At actual size the viewer can copy pixels directly. Transparent images and edits use the CPU. This changes only the display. Printing, conversion, Lanczos resizing and saved image data keep their existing behavior.

No additional graphics package is needed on Windows 11. If hardware rendering is unavailable or a device fails, the window continues using the CPU. To compare performance or troubleshoot a driver, set the environment variable `QIKIMAGE_GPU` to `0` for the viewer process. In PowerShell, run the following in the portable folder.

```powershell
$env:QIKIMAGE_GPU = '0'
.\QikImage.exe 'C:\Pictures\example.jpg'
Remove-Item Env:QIKIMAGE_GPU
```

## Batch numbering and conversion

Press **B** for a folder or use **Select files** for a subset. Files are processed in natural filename order. Use **Test names** to inspect the complete list before anything changes.

| Pattern | Start | Increment | Sample results with JPEG output |
| --- | --- | --- | --- |
| `2026-###` | 34 | 1 | `2026-034.jpg`, `2026-035.jpg`, `2026-036.jpg` |
| `$N-####` | 5 | 5 | `Beach-0005.jpg`, `Boat-0010.jpg` |
| `$N` | 1 | 1 | `Beach.jpg`, `Boat.jpg` |

Each `#` sets a minimum digit width. Numbers can grow beyond that width. `$N` inserts the original name without its extension. `{name}` and `{n}` are aliases for `$N` and `####`. **Remember the next counter value** saves the next number after a successful run. Changing the UI language only changes text. Regional settings remain unchanged.

* **Original format (copy)** makes byte-for-byte copies with the new names.
* **Rename originals in place** prompts for confirmation. If a rename fails or is canceled, the app tries to undo completed moves and reports any names it cannot restore.
* **Choose a format** to convert and rename copies together. Optionally set a maximum long side in pixels. Zero keeps the original size.

All modes check for duplicate or occupied output names first. Existing files are never overwritten by batch jobs. Canceling an export retains completed copies.

**Printing** offers fit inside margins, fill with cropping, physical size at a chosen DPI, and a percentage of that physical size. The image is centered. Portrait and landscape are available.

## Formats and limits

* [Windows Imaging Component](https://learn.microsoft.com/windows/win32/wic/native-wic-codecs) handles ordinary images first, including JPEG, PNG, TIFF, GIF, BMP, ICO and JPEG XR. HEIF, WebP, AVIF, camera raw and other formats depend on installed codecs.
* For more formats, install the [Windows x64 DLL build of ImageMagick 7](https://imagemagick.org/script/download.php#windows) with its registry entries. QikImage loads MagickWand on demand from the machine installation. This adds a fallback for HEIC/HEIF, AVIF, JPEG XL, WebP, PSD, JP2, EXR and QOI when the corresponding delegates are present. Press F1 to check detection. ImageMagick and its codecs are separate downloads.
* Output supports JPEG, PNG, BMP, GIF and TIFF. ImageMagick adds WebP, JPEG XL and AVIF where the encoder is available. HEIC can be opened and rotated. Save as does not encode new HEIC images. WebM is a video container and is skipped.
* The viewer uses the first frame and 8-bit BGRA pixels. It does not play animations, preserve HDR, or provide a color-managed editing workflow. The image limit is 100 megapixels and 65,535 pixels per side. Normal conversion renders a fresh image and discards metadata. JPEG export flattens transparency against white.
## Rotate a copy

Open an unedited original and choose **Image → Lossless rotation**. Angles are clockwise. Select a new filename. The viewer refuses to overwrite existing files or fall back to a lossy conversion.

* **JPEG** rotates compressed coefficients. Files with incomplete edge blocks are refused if the requested transform would trim pixels. An embedded preview may still show the earlier orientation.
* **HEIC / HEIF** updates the container’s `irot` property for the primary still image, its directly linked thumbnails and auxiliary images. The compressed media data stays byte-for-byte intact. A compatible HEIF reader is required to see the change. Tools that ignore these properties or rely only on EXIF may show the old orientation. Mirrored images, movie tracks and unsupported box layouts are refused.
* **PNG** rotates original samples without passing through the 8-bit display buffer. Bit depth, palettes, transparent pixels and common color profiles are preserved. The compressed file changes, and optional text and EXIF metadata are not copied. Animated PNGs are refused.

## Build and test

Use an x64 Windows checkout, MSVC with the Windows SDK, CMake, the .NET 8 SDK, and .NET Framework 4.8. The build uses vswhere, the Visual C++ compiler, NMake and a pinned .NET 4.8 reference package. The first build downloads the libjpeg-turbo source archive and verifies its SHA-256.

```powershell
.\build.ps1 -Test
```

The output is in `bin`. The self-test checks decoding, conversion, natural order, batch safety, resizing, JPEG and PNG transforms, resource loading and UI rendering. Set `QIK_TEST_HEIC` to an HEIC path to test four successive quarter turns on a local fixture. The log and offscreen renders are in `obj`. No test changes machine file associations or prints a page.

For a WSL checkout, run `bash build-wsl.sh` from the repository. It stages sources on the Windows filesystem for MSVC. To package an installer in a Windows checkout after building, use `makensis setup.nsi` with NSIS 3.11 or newer. The installer script also builds with Linux makensis in the staged directory.

## Internals and license

The .NET Framework 4.8 Windows Forms front end uses ResourceManager satellite assemblies. ImageCore.dll is a C++17 library for WIC decoding, the optional MagickWand bridge, separable alpha-aware Lanczos resizing, native JPEG and PNG transforms, drawing and the Windows Recycle Bin. No service or shell extension is installed.

ImageCore delay-loads Direct3D 11 and Direct2D. The graphics device is created on a worker, then used exclusively on the UI thread. It caches a single source texture. A new photo replaces its contents, and resizing the window reuses the uploaded pixels. Rendering is clipped to the visible area. High-quality cubic filtering handles ordinary scaling, while zoom at 200% and above preserves individual pixels. The viewer uses the CPU for sources over 40 megapixels, viewports over 18 megapixels, or dimensions beyond the device limit.

Both renderers write into the Windows Forms back buffer. The UI presents the background, image and selection together. The self-test exercises GPU color, clipping, replacement of same-size images and alpha fallback when hardware is available. The optional `QIKIMAGE_RENDER_PROBE=1` diagnostic exposes a count of successful accelerated paints on the canvas window property `QikImage.GpuFrames`. No images or telemetry leave the computer.

QikImage source and artwork are distributed under the [MIT license](LICENSE). This software is based in part on the work of the Independent JPEG Group. The binary includes [libjpeg-turbo](https://github.com/libjpeg-turbo/libjpeg-turbo) under its own licenses. The accompanying README.ijg and libjpeg-turbo-LICENSE.md contain those notices. The bundled libspng and libpng notices are included alongside them.
