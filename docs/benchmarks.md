# QikImage benchmarks

**How long after pressing Space does the next photo appear?** On this laptop, with the GPU ready, QikImage 0.4.0 took a median **140.4 ms for JPEG** and **775.5 ms for HEIC** when browsing as soon as each photo appeared. A separate launch test measured the cost of starting a fresh viewer.

These are measurements from one Windows 11 laptop. The [benchmark kit](../benchmarks/README.md) includes the timing code, original measurements and a Python script that verifies the logs and recomputes the tables.

## Browsing with Space

The test used Windows 11 Enterprise build 26100, an AMD Ryzen 7 PRO 7840U, Radeon 780M integrated graphics, 32 GB of RAM and a 1920 × 1200 fullscreen canvas. Each folder held 17 images at 4032 × 3024 pixels.

Each row covers 28 timed presses. **Median** is the middle latency. **P90** is the nearest-rank 90th percentile. Lower values mean a shorter wait. **Working set** is the median process working set sampled after each frame. It includes shared pages and does not measure total GPU memory.

| Format | Pause (ms) | Viewer | Median (ms) | P90 (ms) | Working set (MiB) |
| --- | ---: | --- | ---: | ---: | ---: |
| JPEG | 0 | IrfanView 4.76 | 175.7 | 197.4 | 63.8 |
| JPEG | 0 | QikImage 0.4 CPU | 194.5 | 206.0 | 98.2 |
| JPEG | 0 | QikImage 0.4 hybrid | 140.4 | 147.6 | 157.4 |
| JPEG | 350 | IrfanView 4.76 | 193.6 | 212.3 | 63.6 |
| JPEG | 350 | QikImage 0.4 CPU | 198.5 | 225.9 | 99.5 |
| JPEG | 350 | QikImage 0.4 hybrid | 139.6 | 164.0 | 180.7 |
| HEIC | 0 | IrfanView 4.76 | 818.9 | 872.5 | 92.9 |
| HEIC | 0 | QikImage 0.4 CPU | 836.0 | 870.3 | 109.5 |
| HEIC | 0 | QikImage 0.4 hybrid | 775.5 | 828.7 | 163.7 |
| HEIC | 350 | IrfanView 4.76 | 863.7 | 901.8 | 94.5 |
| HEIC | 350 | QikImage 0.4 CPU | 851.3 | 909.4 | 109.8 |
| HEIC | 350 | QikImage 0.4 hybrid | 803.2 | 858.0 | 166.3 |

With no extra pause, hardware scaling cut median latency by **54.1 ms (28%) on JPEG** and **60.4 ms (7%) on HEIC** versus the same executable with acceleration disabled. The GPU saved roughly the same amount of time on each format. HEIC still took much longer overall. Both paths use the same codecs, and this test does not isolate decoder time.

The hybrid path used about **59 MiB more for JPEG** and **54 MiB more for HEIC** than CPU-only rendering during rapid browsing. IrfanView used the least memory in every group. Its CPU and GPU behavior was not instrumented.

### How a transition was timed

1. [The generator](../benchmarks/frames.cpp) mirrored and offset a [libheif sample](https://github.com/strukturag/libheif/blob/master/examples/example.heic) and added a colored center marker. JPEG quality 92 and HEIC quality 85 with the ultrafast preset used the same source pixels per frame.
2. [The Windows probe](../benchmarks/browse.cpp) launched each viewer, found its canvas and verified the first marker. QikImage drew its first frame on the CPU. In hybrid runs the probe then waited for a completed fullscreen GPU paint. CPU-only runs set `QIKIMAGE_GPU=0`.
3. The probe verified the previous marker, started a high-resolution timer, posted Space to the test window and read its center pixel until the expected color appeared. It requested a 1 ms sleep between attempts. For every hybrid transition it also verified that the accelerated paint counter advanced.
4. The rapid test sent the next key as soon as the previous transition had been checked. The paced test waited an additional 350 ms outside the timer. Neither simulates holding down a key. QikImage does no predictive decoding in either case.
5. Each combination ran twice, reversing viewer order for the second pass at that cadence. The first two of 16 transitions per pass warmed up the viewer. **384 verified transitions** yielded **336 timed samples**, including 112 measured accelerated draws.

The interval includes input handling, file access, decoding, scaling, painting and polling. Sampling a window pixel cannot measure physical keystrokes, compositor delay or monitor scanout. IrfanView ran with a separate settings folder. Windows file caches remained enabled. These generated fixtures cover a narrow range of image content, and the two formats use different encoders. Photos, codecs, drivers, window sizes and power settings can change the results.

[Raw JPEG records](../benchmarks/results/0.4.0/space4-JPEG.csv) · [Raw HEIC records](../benchmarks/results/0.4.0/space4-HEIC.csv)

## Opening a single image

[The launch probe](../benchmarks/launch.cpp) started the timer immediately before `CreateProcessW` with one file in its folder. It stopped at the first matching photo marker in the client area, then confirmed the same marker 70 ms later. The confirmation delay is excluded. A visible empty window would fail this test.

Each cell shows the median in milliseconds over **six fresh processes** after one excluded observation. Both versions used the default 1010 × 609 canvas. This measures repeated launches with Windows caches intact. Explorer dispatch and a cold boot are outside the measurement.

| File | QikImage 0.3.0 | QikImage 0.4.0 |
| --- | ---: | ---: |
| JPEG 512 × 384 | 311.6 | 310.7 |
| JPEG 4032 × 3024 | 352.0 | 356.1 |
| HEIC 4032 × 3024 | 1129.7 | 1135.2 |

All median differences were under 6 ms. With six launches per cell, there is little evidence of a material startup change either way. The first paint still uses the CPU.

[Initial observations](../benchmarks/results/0.4.0/startup/v4-first.csv) · [Measured launches](../benchmarks/results/0.4.0/startup/v4-repeat.csv)

### Why decode during window creation?

The [earlier launch series](../benchmarks/results/history/final-repeat.csv) compared 12 fresh processes per cell. Time is in milliseconds from process launch to the image marker. Each viewer used its normal window size, so the amount of scaling differed.

| File | IrfanView 4.76 | QikImage 0.2.0 | QikImage 0.3.0 |
| --- | ---: | ---: | ---: |
| JPEG 512 × 384 | 224.4 | 341.2 | 299.6 |
| JPEG 4032 × 3024 | 358.3 | 501.4 | 356.1 |
| HEIC 512 × 384 | 530.1 | 566.4 | 409.6 |
| HEIC 4032 × 3024 | 1236.2 | 1318.9 | 1156.9 |

Version 0.3.0 overlapped opening the requested image with building the window and deferred menu creation. The large JPEG median fell by 145 ms and the large HEIC by 162 ms. IrfanView retained a substantial lead on the small JPEG. The series measures the combined version change. Individual optimizations were not isolated.

## Runtime and display experiments

These experiments used isolated builds based on [0.3.0](https://github.com/jfbobier/QikImage/commit/6004cab). They informed the implementation. They are separate runs from the 0.4.0 measurements above. Compare columns within each table.

### Windows Forms and .NET

[PNG launches](../benchmarks/results/history/png-repeat.csv) used the same native imaging DLL across QikImage builds. Values are median milliseconds to the photo over 12 launches per cell. R2R means ReadyToRun.

| PNG | IrfanView 4.76 | Framework 4.8 | .NET 11 | .NET 11 R2R |
| --- | ---: | ---: | ---: | ---: |
| Photo 512 × 384 | 236.3 | 300.4 | 427.1 | 409.0 |
| Flat graphic 3840 × 2160 | 345.6 | 377.6 | 467.0 | 462.0 |
| Photo 4032 × 3024 | 525.6 | 457.4 | 498.7 | 488.6 |
| Photo with alpha 4032 × 3024 | 628.6 | 619.2 | 550.8 | 556.4 |

The .NET 11 builds improved the alpha case. Framework 4.8 had lower medians on the other three files. This limited test provided no consistent startup benefit from changing runtimes.

A [separate PictureBox experiment](../benchmarks/results/history/box-repeat.csv) used 12 launches per cell and the same time unit. Both PictureBox variants ran on .NET 11. One used the C++ WIC decoder and the other loaded a Bitmap directly. The controls can use different scaling filters, so image quality may differ.

| File | Framework 4.8 canvas | .NET 11 canvas | WIC + PictureBox | Bitmap + PictureBox |
| --- | ---: | ---: | ---: | ---: |
| Small PNG | 270.2 | 377.4 | 389.2 | 380.4 |
| Flat 4K PNG | 310.7 | 417.9 | 408.4 | 396.6 |
| 12 MP PNG | 374.2 | 446.8 | 423.4 | 409.4 |
| 12 MP PNG with alpha | 515.9 | 471.3 | 423.2 | 420.0 |
| 12 MP JPEG | 330.1 | 438.2 | 421.9 | 417.2 |

### When to initialize the GPU

A .NET 11 prototype loaded an opaque 12 MP PNG and initialized the selected renderer immediately. Each path used six measured launches and ten resizes per launch. The redraw median covers 60 calls per path including device-context handling and transfer to the window buffer. The initial paint is excluded from the redraw column.

| Prototype | Launch to photo | Redraw | Working set at first photo |
| --- | ---: | ---: | ---: |
| GDI | 435.83 ms | 36.85 ms | 104.1 MiB |
| Direct2D at startup | 540.26 ms | 5.07 ms | 184.9 MiB |

Immediate GPU setup added about 104 ms to launch. Reusing the uploaded texture saved about 32 ms per redraw. This led to the [CPU-first design](design.md#why-the-cpu-draws-first) in 0.4.0. A redraw of the same photo skips opening and decoding a new file, so the redraw timing cannot predict Space latency.

[Prototype launches](../benchmarks/results/history/interop-repeat.csv) · [Individual paints](../benchmarks/results/history/repaint.csv) · [Reproduce the tables](../benchmarks/README.md) · [Back to QikImage](../README.md)
