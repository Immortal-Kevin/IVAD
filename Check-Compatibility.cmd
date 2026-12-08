@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\check-compatibility.ps1"
set "result=%errorlevel%"
if not "%result%"=="0" echo See the failure details above and README.md.
if /i not "%~1"=="--no-pause" pause
exit /b %result%
