@echo off
cd /d "%~dp0"
if not defined KANBAN_PORT set KANBAN_PORT=4326
start "" /min cmd /c "timeout /t 2 /nobreak >nul & start http://127.0.0.1:%KANBAN_PORT%"
node server.mjs
pause
