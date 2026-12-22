# How QikImage opens and draws a photo

QikImage is designed for opening one image quickly and walking through a folder. The common actions stay on the keyboard or directly on the canvas. Folder navigation needs a list of names. It needs neither a library database nor a background thumbnail service.

## Decode on demand

**QikImage does no predictive decoding.** Pressing Space requests the next filename. Until then the viewer has no reason to open its image data. This keeps disk and CPU work tied to a user action, avoids retaining speculative bitmaps, and makes switching direction as simple as stepping forward. The trade-off is visible on HEIC files. Each press still pays the cost of opening and decoding that file.

A 4032 × 3024 image in 32-bit BGRA occupies about 46.5 MiB before any display buffers. Guessing the next two images could add another 93 MiB even if the user stops, goes back or closes the viewer.

1. [Program.cs](../Viewer/Program.cs) starts [FirstOpen](../Viewer/FirstOpen.cs) for the file supplied by Explorer or the command line. A worker decodes that specific image while the UI thread builds the window. Menus populate on first use.
2. [Viewer.LoadPath](../Viewer/Viewer.cs) hands the decoded image to the canvas. Folder enumeration and natural filename sorting can finish in the background. Videos are excluded.
3. **Space** and **Backspace** change the requested index. An asynchronous gate serializes navigation decodes. A request number lets the viewer skip obsolete queued work and discard a late result if the user has already moved on. An in-progress codec call can still finish.
4. The current photo remains available during a load. Replacing it disposes of the old photo and its undo state. The viewer can keep one undo step for editing.

This distinguishes the two background operations people may notice after opening a photo. The viewer can enumerate the folder and initialize graphics. Neither task decodes a neighboring image.

## Why Windows Forms and C++

[QikImage.csproj](../QikImage.csproj) targets .NET Framework 4.8 and x64. Windows Forms handles the window, keyboard, dialogs, printing and translated strings. ResourceManager loads the language assemblies. Changing the UI language leaves regional settings alone.

The [native library](../native/core.h) owns decoded pixels and the expensive image operations. It can paint an opaque photo without first building a second full-size managed bitmap. [Photo.cs](../Viewer/Photo.cs) provides access to a bitmap when the managed code needs one. The separation also lets us compare runtimes or display paths with the same decoder.

In the [runtime experiments](benchmarks.md#runtime-and-display-experiments), .NET 11 improved startup for a large PNG with alpha. Framework 4.8 opened the small PNG, flat 4K image and opaque photo sooner. ReadyToRun narrowed some gaps. A stock PictureBox helped transparency in a separate test but changed the scaling behavior and still needed custom work for cropping, selection and panning. The mixed results gave us little reason to require another runtime for the viewer.

## Why the CPU draws first

We measured two different costs. Starting Direct3D and uploading a texture made the first photo slower in a prototype. Once ready, the same device greatly reduced the cost of drawing that photo again. The production implementation separates those costs.

- **First paint.** [Canvas.OnPaint](../Viewer/Canvas.cs) clears the background and draws the image on the CPU. Native code can draw directly into the Windows Forms back buffer. Windows presents the background, photo and selection as one completed frame. This also avoids the partially transparent window we observed when forcing an early paint outside the normal window paint order.
- **Device setup.** After that paint, a queued callback starts [GpuDisplay.Create](../Viewer/GpuDisplay.cs) on a worker. The native DLL delay-loads Direct3D 11 and Direct2D. A native photo from 1 to 40 megapixels can trigger setup. Zooming a smaller image away from actual size can trigger it too. Browsing can continue on the CPU during setup.
- **Later paints.** The UI thread uses the device. [gpu.cpp](../native/gpu.cpp) uploads the current photo into one source texture. Panning and resizing reuse its pixels. A new image replaces them even when its dimensions match. Only the visible area is rendered, read back and copied into the same back buffer. Ordinary scaling uses high-quality cubic filtering. At 200% zoom and above, nearest-neighbor preserves individual pixels.
- **Fallback.** At actual size the CPU can copy pixels directly. Images with transparency, managed edits, sources over 40 MP, visible regions over 18 MP and dimensions beyond device limits also use the CPU. A device failure falls back on the same paint and disables acceleration for that window.

The GPU speeds up display scaling. Codecs, printed output, saved data and [Lanczos 3 resizing](../native/lanczos.cpp) remain independent of that choice. GPU resources cost memory. The [browsing measurements](benchmarks.md#browsing-with-space) include the process working set for both paths.

To compare the CPU path, open a PowerShell session in the portable folder and run the following. The setting applies to processes started from that session.

```powershell
$env:QIKIMAGE_GPU = '0'
.\QikImage.exe 'C:\Pictures\example.jpg'
Remove-Item Env:QIKIMAGE_GPU
```

For timing tests, `QIKIMAGE_RENDER_PROBE=1` exposes the count of completed accelerated paints as the canvas window property `QikImage.GpuFrames`. The benchmark checks that the count advances when each new marker appears.

## Why some operations bypass the display bitmap

[WIC](../native/images.cpp) is the first choice for codecs installed with Windows. An optional [ImageMagick bridge](../native/modern.cpp) covers more formats without loading another image stack at every launch. The display uses 8-bit BGRA. Converting a file through that buffer can change metadata, bit depth and compression.

Lossless rotation therefore follows the source representation. JPEG rotates compressed coefficients, [HEIF](../Viewer/HeifRotation.cs) edits orientation properties and [PNG](../native/png.cpp) rotates the original samples. These commands write a new file and reject unsupported cases. See the [format limits](../README.md#lossless-rotation).

[BatchPlan](../Viewer/BatchPlan.cs) checks destination names before the job starts. A copy keeps the original bytes, conversion creates a fresh image and in-place renaming asks for confirmation. In-place renaming attempts rollback on failure. An interrupted export can leave completed copies. These choices let users preview a job and identify what changed.

[Back to QikImage](../README.md) · [Measurement methods and results](benchmarks.md)
