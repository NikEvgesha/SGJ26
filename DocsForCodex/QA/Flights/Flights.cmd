@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist "TerraMorphing.exe" (
  echo Copy Flights.cmd next to TerraMorphing.exe in the Development Build.
  pause
  exit /b 1
)
".\TerraMorphing.exe" -flight-preview
