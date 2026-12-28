@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist "TerraMorphing.exe" goto missing
if not exist "Garden.world" goto missing
".\TerraMorphing.exe" -garden-preview
exit /b %errorlevel%
:missing
echo Copy Garden.cmd and Garden.world next to TerraMorphing.exe.
pause
exit /b 1
