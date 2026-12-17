@echo off
setlocal
set "PSModulePath="
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-LimitsMeter.ps1" %*
if errorlevel 1 (
    echo.
    pause
    exit /b 1
)
