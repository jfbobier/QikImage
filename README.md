<p align="center"><img src="brand/photo.png" width="88" alt="QikImage logo"></p>

# QikImage

**View, convert, organize.** A keyboard-first image viewer for Windows 11 x64. Open a photo, press **Space** to browse the folder, drag to crop, or press **B** to rename and convert a selection in one pass.

QikImage reads filenames in natural order and decodes a photo only when you ask for it. There is no catalog, thumbnail cache, predictive decoding or video playback.

[Download a release](https://github.com/jfbobier/QikImage/releases/latest) · [Build from source](#build-and-test) · [Design decisions](docs/design.md) · [Benchmarks](docs/benchmarks.md)

## Get started

This README describes the **0.4.1 source**. Check the [release notes](https://github.com/jfbobier/QikImage/releases) for the features in each published build. The original 0.1.0 downloads predate GPU rendering and lossless HEIC and PNG rotation.

- **Installer** — Run the x64 setup executable to install in Program Files for all users. Setup adds a Start menu shortcut and registers QikImage with **Open with** and **Default apps**. Choose your default extensions in Windows Settings from the last setup page or **Help → Default apps**. Uninstall through Settings.
- **Portable** — Extract the ZIP and run `QikImage.exe`. Keep the DLL, configuration file and language folders together. The portable build leaves file associations alone.

The Windows builds are unsigned. Compare the SHA-256 digest of the downloaded file with the published checksums. Windows may show a publisher warning. Downloads built by GitHub Actions also carry a [build provenance attestation](#releases).

## Everyday controls

| Action | How |
| --- | --- |
| Open | Drop a file, press **Ctrl+O** or pass its path on the command line |
| Next / previous | **Space** or **Right** / **Backspace** or **Left** |
| Full screen | **Enter** or **F11**. **Esc** exits |
| Crop | Drag a rectangle, then click inside it or press **C** or **Ctrl+Y** |
| Cancel selection / undo last edit | **Esc** / **Ctrl+Z** |
| Zoom / pan | Wheel or **+** and **−** / drag with the right or middle mouse button |
| Actual pixels / fit without enlarging | **1** / **F** |
| Resize using Lanczos 3 | **Ctrl+R** |
| Save as or convert | **Ctrl+S** |
| Batch rename and conversion | **B** |
| Print | **Ctrl+P** |
| Move to the Recycle Bin | **Delete** on a supported local fixed drive |
| Rotate a copy losslessly | **Image → Lossless rotation** → 90°, 180° or 270° clockwise |

The status bar shows zero-based X and Y coordinates and the selected width and height in pixels. The Language menu offers English (default), French, Spanish, Portuguese and Simplified Chinese. Switching languages changes the interface text only.

Printing centers the image in portrait or landscape. Choose fit inside margins, fill with cropping, physical size at a chosen DPI or a percentage of that size.

## Number and convert a folder

Press **B** to work on a folder or choose **Select files** for a subset. Pick an output format and use **Test names** to review the entire list in natural filename order.

| Pattern | Start | Increment | Example JPEG output |
| --- | ---: | ---: | --- |
| `2026-###` | 34 | 1 | `2026-034.jpg`, `2026-035.jpg`, `2026-036.jpg` |
| `$N-####` | 5 | 5 | `Beach-0005.jpg`, `Boat-0010.jpg` |
| `$N` | 1 | 1 | `Beach.jpg`, `Boat.jpg` |

Each run of `#` characters sets the minimum digit width. Numbers can grow past it. `$N` inserts the original name without the extension. `{name}` and `{n}` are aliases for `$N` and `####`. **Remember the next counter value** saves the next number after a successful run.

- **Original format (copy)** makes byte-for-byte copies under new names.
- **Rename originals in place** asks for confirmation. On cancellation or failure QikImage tries to reverse completed moves and reports any files it could not restore.
- **Convert and rename** by choosing a destination format. Optionally set the maximum long side in pixels. Zero keeps the original size.

Batch jobs check for duplicate or occupied destinations and never overwrite existing files. Canceling an export leaves completed copies in place.

## Image formats

| Operation | Support |
| --- | --- |
| Open | Windows Imaging Component (WIC) handles JPEG, PNG, TIFF, GIF, BMP, ICO and JPEG XR. HEIC/HEIF, WebP, AVIF and camera raw support depends on installed codecs. |
| Optional decoding | ImageMagick 7 can add HEIC/HEIF, AVIF, JPEG XL, WebP, PSD, JP2, EXR and QOI depending on its delegates. |
| Save as | JPEG, PNG, BMP, GIF and TIFF. ImageMagick can add WebP, JPEG XL and AVIF. HEIC encoding is unavailable. |

To enable the optional fallback, install the [Windows x64 DLL build of ImageMagick 7](https://imagemagick.org/script/download.php#windows) with its registry entries. Press **F1** to check detection. QikImage loads MagickWand on demand, applies the same size limits as the viewer and turns off ImageMagick's disk cache, so an oversized file fails instead of filling the temporary folder.

The viewer displays the first frame in 8-bit BGRA. For a layered Photoshop file that is the flattened composite. It skips video containers such as WebM. The limit is 100 megapixels and 65,535 pixels per side. Ordinary conversion creates a fresh image, discards metadata and flattens transparency against white for JPEG. The viewer does not preserve HDR or provide a color-managed editing workflow.

### Lossless rotation

Open the unedited file and choose a **new** destination. QikImage refuses unsupported transformations and existing destinations. The meaning of lossless depends on the format.

- **JPEG** rotates compressed coefficients. If an incomplete edge block would require trimming pixels, the operation stops. An embedded preview can retain the old orientation.
- **HEIC / HEIF** changes the `irot` property for the primary still image, its thumbnails, their auxiliary images such as alpha, depth and gain maps, and the HDR tone map that iPhones write since iOS 18. Compressed media bytes are unchanged. Readers that ignore this property may show the old orientation. Mirrored images, movie tracks, overlays and other images derived from the primary, tone maps whose rotation differs from the photo's and other unsupported layouts are refused.
- **PNG** rotates the original samples, preserving bit depth, palettes, transparency and common color profiles. Compression changes. Optional text and EXIF are omitted. Animated PNGs are refused.

## Performance

The CPU draws the first photo while the GPU stays out of the launch path. After that, Direct2D can scale opaque images as you browse, zoom or resize. The CPU takes over when acceleration is unavailable. Set `QIKIMAGE_GPU=0` before starting the viewer to disable it.

On one Ryzen 7 PRO 7840U laptop with Radeon 780M graphics, the median time from **Space** to the next 12 MP photo at 1920 × 1200 was **140 ms for JPEG** and **776 ms for HEIC** with the GPU ready. CPU-only medians were 195 ms and 836 ms. Acceleration increased the median process working set by about 54–59 MiB in these runs.

[See the full results](docs/benchmarks.md) for startup, IrfanView comparisons, memory, .NET experiments and limitations. The [benchmark kit](benchmarks/README.md) includes raw measurements and instructions to repeat the tests.

## Build and test

Use a Windows x64 checkout with the Visual Studio C++ x64 tools, Windows SDK, CMake, a modern .NET SDK (8 or later) and .NET Framework 4.8. The SDK builds the Windows Forms application for `net48`. It is only needed on the build machine.

```powershell
gh repo clone jfbobier/QikImage
Set-Location QikImage
.\build.ps1 -Test
.\bin\QikImage.exe
```

The build locates MSVC with `vswhere`, restores the NuGet packages locked by version and content hash in `packages.lock.json`, and checks the SHA-256 digest of the libjpeg-turbo 3.2.2 source archive. The first build needs network access. Run `.\package.ps1` after building, or add `-Package` to `build.ps1`, to create the portable ZIP, the installer and `SHA256SUMS.txt` in `release`. It downloads NSIS 3.13 once and checks its SHA-256 digest.

From a WSL checkout, run `bash build-wsl.sh`. It copies the sources to a staging folder on Windows, `%TEMP%\QikImage-build` unless `QIK_STAGE` names another, and keeps the compiled dependencies there between runs. It then builds and tests with MSVC and prints the folder. Extra arguments go to `build.ps1`, for example `bash build-wsl.sh -Package`.

### Tests

The [NUnit suite](Tests/) runs on .NET Framework 4.8 x64 against the same native library as the viewer. `.\build.ps1 -Test` runs every test. Add `-Filter` to run part of it, for example `-Filter "TestCategory=HEIF"` or `-Filter "TestCategory!=UI"`.

| Category | Covers |
| --- | --- |
| Codecs, Rendering | Encoders, Lanczos resizing, atomic saves, folder order, first open, native painting |
| Orientation | All eight EXIF orientations, decoded and turned losslessly in each direction |
| Rotation, HEIF | JPEG, PNG and HEIF lossless rotation, including palette, interlaced and refused files |
| Batch, Printing | Naming patterns, conflicts, rename rollback, export and page layout |
| UI | Translations, dialogs, keyboard and menu browsing under the Windows message loop |
| GPU, ImageMagick | Direct2D drawing and the optional decoders. These skip when unavailable |

HEIF structure tests build their files in code. Decoding the [small fixtures](Tests/Fixtures/) needs a HEIF decoder from Windows or ImageMagick. Set `QIK_TEST_HEIC` to a local camera HEIC to include four successive quarter turns of that file. Results and the offscreen renders are written to `obj/TestResults`. Tests leave file associations alone and send nothing to the printer.

### Releases

[GitHub Actions](.github/workflows/build.yml) builds, tests and packages every push and keeps the downloads as workflow artifacts. To publish a version:

1. Set the version in `QikImage.csproj` and `app.manifest`, update this README and commit.
2. Push a matching tag, for example `git tag v0.5.0` and `git push origin v0.5.0`.
3. The workflow checks the tag against the project, builds the downloads from that commit, records build provenance and attaches the files to a draft release. Review the notes and publish it. Pushing the tag of an existing release replaces its files.

To confirm that a download came from this repository's workflow, run `gh attestation verify QikImage-0.4.1-Setup-x64.exe --repo jfbobier/QikImage`.

## License

QikImage source and artwork are available under the [MIT license](LICENSE). This software is based in part on the work of the Independent JPEG Group. Binaries include [libjpeg-turbo](https://github.com/libjpeg-turbo/libjpeg-turbo) under its own licenses. See the bundled `README.ijg`, `libjpeg-turbo-LICENSE.md`, libspng and libpng notices. ImageMagick and its codecs are separate downloads.
