#!/usr/bin/env bash
# Build and test on the Windows host from a WSL checkout. Extra arguments go to
# build.ps1, for example: bash build-wsl.sh -Filter "TestCategory=HEIF"
set -euo pipefail
cd "$(dirname "$0")"
win_temp=$(cmd.exe /d /c 'echo %TEMP%' 2>/dev/null | tr -d '\r')
# One staging folder keeps the downloaded and compiled dependencies between
# builds. Set QIK_STAGE to a WSL path to use another folder.
stage=${QIK_STAGE:-$(wslpath -u "$win_temp")/QikImage-build}
mkdir -p "$stage"
excludes=(--exclude=.git --exclude=.deps --exclude=bin --exclude=obj --exclude='*-Setup-x64.exe')
if command -v rsync >/dev/null; then
    rsync -rt --delete "${excludes[@]}" ./ "$stage/"
else
    tar "${excludes[@]}" -cf - . | tar -C "$stage" -xf -
fi
cd "$stage"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\\build.ps1 -Test "$@"
if command -v makensis >/dev/null; then makensis setup.nsi; fi
printf 'Build directory %s\n' "$(wslpath -w "$stage")"
