@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist "TerraMorphing.exe" (
  echo Copy PlanetSize.cmd next to TerraMorphing.exe
  pause
  exit /b 1
)
chcp 65001 >nul
echo.
echo   Little Planet     /     Сравнение радиусов
echo.
echo   1    60 м
echo   2    90 м
echo   3   105 м
echo   4   120 м    Контрольная копия
echo   5   150 м
echo.
echo   У каждого размера своё сохранение.
echo   Для совместной игры выберите одинаковый размер.
echo   На поверхности G поворачивает к низине. Бег — Shift + W.
echo.
choice /C 12345Q /N /M "Выберите 1–5, для выхода нажмите Q   "
if errorlevel 6 exit /b 0
if errorlevel 5 goto r150
if errorlevel 4 goto r120
if errorlevel 3 goto r105
if errorlevel 2 goto r90
if not errorlevel 1 exit /b 1
".\TerraMorphing.exe" -planet-trial 60
exit /b
:r90
".\TerraMorphing.exe" -planet-trial 90
exit /b
:r105
".\TerraMorphing.exe" -planet-trial 105
exit /b
:r120
".\TerraMorphing.exe" -planet-trial 120
exit /b
:r150
".\TerraMorphing.exe" -planet-trial 150
