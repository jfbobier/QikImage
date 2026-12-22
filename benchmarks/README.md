# Reproduce the QikImage measurements

[Results and interpretation](../docs/benchmarks.md) · [Design decisions](../docs/design.md) · [QikImage](../README.md)

## Recalculate the published tables

Run this from the repository root with Python 3.9 or later. It uses the standard library and reads only the checked-in CSV files. No Windows installation or photos are needed for this step.

```sh
python benchmarks/summarize.py --history
```

The script validates the frame sequence, dimensions, warmup flags, marker colors, GPU counters and measured launch counts. It prints median latency, nearest-rank P90 and median process working set for every browsing group.

- [results/0.4.0](results/0.4.0/) contains the two browsing logs, an initial observation for each startup case and the six measured launches per case. In the browsing logs, `included=1` marks timed transitions. The first two keypresses per pass are excluded.
- [results/history](results/history/) contains earlier startup, PNG runtime, PictureBox and GPU prototype logs. `final-repeat.csv` compares 0.2.0 and 0.3.0 with IrfanView. The repaint data includes initial observations. Only process IDs in `interop-repeat.csv` count toward the reported redraw results, and each initial paint is dropped. These archived experiments can be reanalyzed. The prototype applications are separate from the production viewer.

## Repeat the 0.4.0 benchmark on Windows

Use a scratch directory outside the checkout. The probes create CSV files there and replace them on subsequent runs. They launch visible viewer windows, keep the display awake for the test, send keys only to their own test windows and close the processes they start. Leave those windows undisturbed during a run.

### Prepare the two builds

Use an x64 Windows checkout with the [QikImage build prerequisites](../README.md#build-and-test), Git and Python. The following PowerShell commands use a new temporary directory and detached worktrees at the exact source revisions used for the measurements. They leave your current branch alone.

```powershell
$repo = (git rev-parse --show-toplevel)
$lab = Join-Path $env:TEMP ("QikImage-bench-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $lab | Out-Null
Copy-Item -Path "$repo\benchmarks\*" -Destination $lab -Recurse
git -C $repo worktree add --detach "$lab\source03" 6004cab
git -C $repo worktree add --detach "$lab\source04" 5637bd2
foreach ($version in '03','04') {
    powershell.exe -NoProfile -File "$lab\source$version\build.ps1" -Test
    if ($LASTEXITCODE) { throw "Build failed for $version" }
    Copy-Item -LiteralPath "$lab\source$version\bin" -Destination "$lab\v$version" -Recurse
}
Set-Location -LiteralPath $lab
cmd.exe /d /c build.cmd
```

Alternatively, copy the contents of existing 0.3.0 and 0.4.0 builds into `v03` and `v04`. Both folders should contain `QikImage.exe` and `ImageCore.dll` at their root.

### Generate the test images

Use ImageMagick with HEIC support on Windows and a WSL Arch environment with g++, libpng, cjpeg, heif-enc with an HEVC encoder, and FFmpeg. The generated input images are local to the test. The repository contains no photos or third-party viewer binaries.

```powershell
curl.exe -fsSL https://raw.githubusercontent.com/strukturag/libheif/master/examples/example.heic -o example.heic
magick 'example.heic[0]' -depth 8 PNG24:seed.png
wsl.exe -d Arch --exec bash prepare.sh
```

[prepare.sh](prepare.sh) generates two sets of 17 photos with matching center markers, then copies a single image into each launch folder. Encoder versions and the upstream sample can affect the results.

### Run and verify

Use IrfanView 4.76 x64 at `C:\Program Files\IrfanView\i_view64.exe`, working HEIC decoding in both viewers, and a GPU capable of the QikImage hardware path. The probe uses a separate IrfanView settings folder named `iv`. Close other viewer windows. The original display was 1920 × 1200. QikImage used its default 1010 × 609 windowed canvas.

```powershell
.\browse.exe pilot
.\browse.exe JPEG
.\browse.exe HEIC
.\launch.exe first
.\launch.exe repeat
python summarize.py .
```

The pilot checks three transitions per viewer and format. Stop if a probe exits with an error. The hybrid measurements require confirmed hardware drawing, including a completed GPU paint before the first timed keypress. A CPU fallback fails the test. The probe records the pilot separately and excludes it from the tables.

For another fullscreen resolution, pass `--width` and `--height` to `summarize.py`. Compare the results only with runs using that same setup. Startup checks still expect the original windowed canvas size.

When you have finished, the two unmodified worktrees can be unregistered and removed with Git. The scratch directory keeps the copied viewer builds and any results.

```powershell
git -C $repo worktree remove "$lab\source03"
git -C $repo worktree remove "$lab\source04"
```
