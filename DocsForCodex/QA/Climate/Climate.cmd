@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist "TerraMorphing.exe" goto missing
if not exist "Climate.world" goto missing
".\TerraMorphing.exe" -climate-preview
exit /b %errorlevel%
:missing
echo Copy Climate.cmd and Climate.world next to TerraMorphing.exe.
pause
exit /b 1
