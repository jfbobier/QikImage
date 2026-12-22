param([switch]$Test, [string]$Filter, [switch]$Package)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
function Check-Exit { if ($LASTEXITCODE) { throw "Build failed ($LASTEXITCODE)" } }
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw "Install MSVC x64 and a Windows SDK first." }
$env:QIK_VC = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
New-Item -ItemType Directory -Force -Path .deps,bin,obj | Out-Null
$version = '3.2.2'
$hash = '6d47c2b56790451c118a7a5d6a905c7a0f0ca51ba7adeaf5321f576d95ed385a'
$env:QIK_JPEG = ".deps\libjpeg-turbo-$version"
$archive = ".deps\jpeg-$version.tar.gz"
if (!(Test-Path $archive)) {
    curl.exe -fsSL "https://github.com/libjpeg-turbo/libjpeg-turbo/releases/download/$version/libjpeg-turbo-$version.tar.gz" -o $archive
    Check-Exit
}
if ((Get-FileHash -Algorithm SHA256 $archive).Hash -ne $hash) { throw 'Unexpected libjpeg-turbo archive hash' }
if (!(Test-Path "$env:QIK_JPEG\src\turbojpeg.h")) {
    tar.exe -xf $archive -C .deps
    Check-Exit
}
cmd.exe /d /c native\build.cmd
Check-Exit
dotnet build QikImage.csproj -c Release --nologo
Check-Exit
Copy-Item -LiteralPath LICENSE -Destination bin\LICENSE.txt
Copy-Item -LiteralPath "$env:QIK_JPEG\LICENSE.md" -Destination bin\libjpeg-turbo-LICENSE.md
Copy-Item -LiteralPath "$env:QIK_JPEG\README.ijg" -Destination bin\README.ijg
Copy-Item -LiteralPath "$env:QIK_JPEG\src\spng\LICENSE" -Destination bin\libspng-LICENSE.txt
Copy-Item -LiteralPath "$env:QIK_JPEG\src\spng\libpng-LICENSE.txt" -Destination bin\libpng-LICENSE.txt
Copy-Item -LiteralPath README.md -Destination bin\
if ($Test) {
    # Example filters: "TestCategory=HEIF", "TestCategory!=UI", "FullyQualifiedName~Orientation".
    $arguments = @('test', 'Tests\QikImage.Tests.csproj', '-c', 'Release', '--nologo',
        '--results-directory', 'obj\TestResults',
        '--logger', 'console;verbosity=normal', '--logger', 'trx;LogFileName=QikImage.Tests.trx')
    if ($Filter) { $arguments += @('--filter', $Filter) }
    dotnet @arguments
    if ($LASTEXITCODE) { throw "Tests failed ($LASTEXITCODE)" }
}
if ($Package) { & "$PSScriptRoot\package.ps1" }
