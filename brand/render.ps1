# Regenerate the Windows multi-resolution icon from the vector master.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    magick -background none -density 384 photo.svg -resize 256x256 -depth 8 PNG32:photo.png
    if ($LASTEXITCODE) { throw 'SVG render failed' }
    magick photo.png -define icon:auto-resize=256,128,96,64,48,40,32,24,20,16 QikImage.ico
    if ($LASTEXITCODE) { throw 'ICO render failed' }
} finally { Pop-Location }
