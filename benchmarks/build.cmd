@echo off
setlocal
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cl /std:c++17 /nologo /MT /O2 /EHsc /W4 browse.cpp /Fe:browse.exe || exit /b 1
cl /std:c++17 /nologo /MT /O2 /EHsc /W4 launch.cpp /Fe:launch.exe || exit /b 1
