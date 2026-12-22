Unicode true
ManifestDPIAware true
RequestExecutionLevel admin
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
; package.ps1 passes the version from QikImage.csproj.
!ifndef VER
  !error "Run package.ps1, or pass /DVER=x.y.z to makensis"
!endif
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\QikImage"
!define CAPS "Software\QikImage\Capabilities"
!define PROGRAM "QikImage.Image"
Name "QikImage"
OutFile "QikImage-${VER}-Setup-x64.exe"
InstallDir "$PROGRAMFILES64\QikImage"
VIProductVersion "${VER}.0"
VIAddVersionKey "ProductName" "QikImage"
VIAddVersionKey "FileDescription" "QikImage Setup"
VIAddVersionKey "FileVersion" "${VER}"
VIAddVersionKey "ProductVersion" "${VER}"
VIAddVersionKey "LegalCopyright" "Copyright 2026 QikImage contributors"
!define MUI_ICON "brand\QikImage.ico"
!define MUI_UNICON "brand\QikImage.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "$(Defaults)"
!define MUI_FINISHPAGE_RUN_FUNCTION OpenDefaults
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "Spanish"
!insertmacro MUI_LANGUAGE "PortugueseBR"
!insertmacro MUI_LANGUAGE "SimpChinese"
LangString Defaults ${LANG_ENGLISH} "Choose image types in Windows Default Apps"
LangString Defaults ${LANG_FRENCH} "Choisir les formats dans les applications par défaut de Windows"
LangString Defaults ${LANG_SPANISH} "Elegir formatos en las aplicaciones predeterminadas de Windows"
LangString Defaults ${LANG_PORTUGUESEBR} "Escolher formatos nos aplicativos padrão do Windows"
LangString Defaults ${LANG_SIMPCHINESE} "在 Windows 默认应用中选择图片类型"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "QikImage requires 64-bit Windows."
    Abort
  ${EndIf}
  SetRegView 64
  SetShellVarContext all
FunctionEnd
Function OpenDefaults
  ExecShell "open" "ms-settings:defaultapps?registeredAppMachine=QikImage"
FunctionEnd
Function un.onInit
  SetRegView 64
  SetShellVarContext all
FunctionEnd

!macro Register EXT
  WriteRegStr HKLM "${CAPS}\FileAssociations" ".${EXT}" "${PROGRAM}"
  WriteRegStr HKLM "Software\Classes\.${EXT}\OpenWithProgids" "${PROGRAM}" ""
!macroend
!macro Unregister EXT
  DeleteRegValue HKLM "Software\Classes\.${EXT}\OpenWithProgids" "${PROGRAM}"
  DeleteRegKey /ifempty HKLM "Software\Classes\.${EXT}\OpenWithProgids"
!macroend
!macro Formats ACTION
  !insertmacro ${ACTION} jpg
  !insertmacro ${ACTION} jpeg
  !insertmacro ${ACTION} jpe
  !insertmacro ${ACTION} jfif
  !insertmacro ${ACTION} png
  !insertmacro ${ACTION} bmp
  !insertmacro ${ACTION} dib
  !insertmacro ${ACTION} gif
  !insertmacro ${ACTION} tif
  !insertmacro ${ACTION} tiff
  !insertmacro ${ACTION} ico
  !insertmacro ${ACTION} jxr
  !insertmacro ${ACTION} wdp
  !insertmacro ${ACTION} hdp
  !insertmacro ${ACTION} heic
  !insertmacro ${ACTION} heif
  !insertmacro ${ACTION} avif
  !insertmacro ${ACTION} webp
  !insertmacro ${ACTION} jxl
  !insertmacro ${ACTION} dng
  !insertmacro ${ACTION} cr2
  !insertmacro ${ACTION} cr3
  !insertmacro ${ACTION} nef
  !insertmacro ${ACTION} nrw
  !insertmacro ${ACTION} arw
  !insertmacro ${ACTION} orf
  !insertmacro ${ACTION} rw2
  !insertmacro ${ACTION} raf
  !insertmacro ${ACTION} pef
  !insertmacro ${ACTION} srw
  !insertmacro ${ACTION} dds
  !insertmacro ${ACTION} psd
  !insertmacro ${ACTION} jp2
  !insertmacro ${ACTION} exr
  !insertmacro ${ACTION} qoi
!macroend
!macro Satellite LANG
  SetOutPath "$INSTDIR\${LANG}"
  File "bin\${LANG}\QikImage.resources.dll"
!macroend
!macro RemoveSatellite LANG
  Delete "$INSTDIR\${LANG}\QikImage.resources.dll"
  RMDir "$INSTDIR\${LANG}"
!macroend

Section "QikImage" Main
  SetOutPath "$INSTDIR"
  File "bin\QikImage.exe"
  File "bin\QikImage.exe.config"
  File "bin\ImageCore.dll"
  File "bin\LICENSE.txt"
  File "bin\README.md"
  File "bin\libjpeg-turbo-LICENSE.md"
  File "bin\README.ijg"
  File "bin\libspng-LICENSE.txt"
  File "bin\libpng-LICENSE.txt"
  !insertmacro Satellite "fr"
  !insertmacro Satellite "es"
  !insertmacro Satellite "pt"
  !insertmacro Satellite "zh-Hans"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\QikImage.lnk" "$INSTDIR\QikImage.exe"
  WriteRegStr HKLM "${UNKEY}" "DisplayName" "QikImage"
  WriteRegStr HKLM "${UNKEY}" "DisplayVersion" "${VER}"
  WriteRegStr HKLM "${UNKEY}" "Publisher" "QikImage contributors"
  WriteRegStr HKLM "${UNKEY}" "DisplayIcon" "$INSTDIR\QikImage.exe,0"
  WriteRegStr HKLM "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKLM "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNKEY}" "NoRepair" 1
  WriteRegStr HKLM "Software\Classes\${PROGRAM}" "" "QikImage"
  WriteRegStr HKLM "Software\Classes\${PROGRAM}\DefaultIcon" "" '"$INSTDIR\QikImage.exe",0'
  WriteRegStr HKLM "Software\Classes\${PROGRAM}\shell\open\command" "" '"$INSTDIR\QikImage.exe" "%1"'
  WriteRegStr HKLM "${CAPS}" "ApplicationName" "QikImage"
  WriteRegStr HKLM "${CAPS}" "ApplicationDescription" "View, convert, organize."
  WriteRegStr HKLM "${CAPS}" "ApplicationIcon" '"$INSTDIR\QikImage.exe",0'
  !insertmacro Formats Register
  WriteRegStr HKLM "Software\RegisteredApplications" "QikImage" "${CAPS}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "Uninstall"
  DeleteRegValue HKLM "Software\RegisteredApplications" "QikImage"
  !insertmacro Formats Unregister
  DeleteRegKey HKLM "Software\Classes\${PROGRAM}"
  DeleteRegKey HKLM "${CAPS}"
  DeleteRegKey /ifempty HKLM "Software\QikImage"
  DeleteRegKey HKLM "${UNKEY}"
  Delete "$SMPROGRAMS\QikImage.lnk"
  !insertmacro RemoveSatellite "fr"
  !insertmacro RemoveSatellite "es"
  !insertmacro RemoveSatellite "pt"
  !insertmacro RemoveSatellite "zh-Hans"
  Delete "$INSTDIR\QikImage.exe"
  Delete "$INSTDIR\QikImage.exe.config"
  Delete "$INSTDIR\ImageCore.dll"
  Delete "$INSTDIR\LICENSE.txt"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\libjpeg-turbo-LICENSE.md"
  Delete "$INSTDIR\README.ijg"
  Delete "$INSTDIR\libspng-LICENSE.txt"
  Delete "$INSTDIR\libpng-LICENSE.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd
