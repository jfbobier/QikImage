# Package a finished build as a portable ZIP and an NSIS installer, then write
# SHA256SUMS.txt, all in release\. Run build.ps1 first. On a release build,
# pass the tag (for example -Tag v0.5.0) to check it against the project.
param([string]$Tag)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

# QikImage.csproj holds the version. The manifest must agree with it.
[xml]$project = Get-Content -LiteralPath QikImage.csproj
$version = @($project.Project.PropertyGroup.Version | Where-Object { $_ })[0]
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Unexpected project version '$version'" }
[xml]$manifest = Get-Content -LiteralPath app.manifest
$identity = $manifest.assembly.assemblyIdentity.version
if ($identity -ne "$version.0") { throw "app.manifest has version $identity but QikImage.csproj has $version" }
if ($Tag -and $Tag -ne "v$version") { throw "Tag $Tag does not match the project version $version" }

# Both downloads contain exactly these files.
$files = 'QikImage.exe', 'QikImage.exe.config', 'ImageCore.dll', 'README.md', 'README.ijg', 'LICENSE.txt',
    'libjpeg-turbo-LICENSE.md', 'libpng-LICENSE.txt', 'libspng-LICENSE.txt',
    'es\QikImage.resources.dll', 'fr\QikImage.resources.dll', 'pt\QikImage.resources.dll', 'zh-Hans\QikImage.resources.dll'
foreach ($file in $files) {
    if (!(Test-Path -LiteralPath "bin\$file")) { throw "bin\$file is missing. Run build.ps1 first." }
}

$nsis = '3.13'
$nsisHash = 'ba63dffc4410ee89193e1cb5a41989991bd77c61068da17e3156d136b7b0b3d8'
$nsisArchive = ".deps\nsis-$nsis.zip"
$makensis = ".deps\nsis-$nsis\makensis.exe"
New-Item -ItemType Directory -Force -Path .deps | Out-Null
if (!(Test-Path $nsisArchive)) {
    curl.exe -fsSL --retry 3 "https://downloads.sourceforge.net/project/nsis/NSIS%203/$nsis/nsis-$nsis.zip" -o $nsisArchive
    if ($LASTEXITCODE) { throw "NSIS download failed ($LASTEXITCODE)" }
}
if ((Get-FileHash -Algorithm SHA256 $nsisArchive).Hash -ne $nsisHash) { throw 'Unexpected NSIS archive hash' }
if (!(Test-Path $makensis)) {
    tar.exe -xf $nsisArchive -C .deps
    if ($LASTEXITCODE) { throw "NSIS extraction failed ($LASTEXITCODE)" }
}

$out = Join-Path $PSScriptRoot 'release'
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Path $out | Out-Null
$zipName = "QikImage-$version-Portable-x64.zip"
$setupName = "QikImage-$version-Setup-x64.exe"

# ZipArchive writes forward slashes in entry names on every PowerShell version.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open((Join-Path $out $zipName), 'Create')
try {
    foreach ($file in $files) {
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, (Join-Path $PSScriptRoot "bin\$file"), $file.Replace('\', '/'), 'Optimal')
    }
}
finally { $zip.Dispose() }

& $makensis /V2 "/DVER=$version" setup.nsi
if ($LASTEXITCODE) { throw "makensis failed ($LASTEXITCODE)" }
Move-Item -LiteralPath $setupName -Destination (Join-Path $out $setupName)

$sums = foreach ($name in $zipName, $setupName) {
    '{0}  {1}' -f (Get-FileHash -Algorithm SHA256 (Join-Path $out $name)).Hash.ToLowerInvariant(), $name
}
[IO.File]::WriteAllText((Join-Path $out 'SHA256SUMS.txt'), ($sums -join "`n") + "`n")
Get-ChildItem -LiteralPath $out | ForEach-Object { '{0,10}  {1}' -f $_.Length, $_.Name }
