#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
win_temp=$(cmd.exe /d /c 'echo %TEMP%' 2>/dev/null | tr -d '\r')
base=$(wslpath -u "$win_temp")
stage=$(mktemp -d "$base/QikImage-build-XXXXXXXX")
tar --exclude=.git --exclude=.deps --exclude=bin --exclude=obj --exclude='*-Setup-x64.exe' -cf - . | tar -C "$stage" -xf -
cd "$stage"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\\build.ps1 -Test
if command -v makensis >/dev/null; then makensis setup.nsi; fi
printf 'Build directory %s\n' "$(wslpath -w "$stage")"
