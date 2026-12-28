@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist "TerraMorphing.exe" (
  echo Copy FirstTree.cmd and FirstTree.world next to TerraMorphing.exe.
  pause
  exit /b 1
)
if not exist "FirstTree.world" (
  echo Missing FirstTree.world
  pause
  exit /b 1
)
".\TerraMorphing.exe" -tree-preview
