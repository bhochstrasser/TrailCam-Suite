@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TrailCam Suite - Build Installer
pushd "%~dp0" || goto :location
if not exist "Build-Installer.ps1" goto :missing
if not exist "TrailCamSuite.iss" goto :missing
if not exist "..\TrailCamSuite.slnx" goto :missing
where dotnet.exe >nul 2>&1 || goto :sdk
echo Building TrailCam Suite installer...
echo.
rem Bypass is limited to this PowerShell process; no machine policy is changed.
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-Installer.ps1" %*
set "BUILD_RC=%ERRORLEVEL%"
if not "%BUILD_RC%"=="0" goto :failed

echo.
echo Build completed successfully. Installer and SHA-256 checksum are in:
echo "%CD%\output"
popd
pause
exit /b 0

:missing
echo Place both scripts in the TrailCam Suite Installer folder next to TrailCamSuite.iss.
goto :fail
:sdk
echo Install the .NET 11 SDK on the build PC.
goto :fail
:failed
echo.
echo Build failed with exit code %BUILD_RC%. Do not use an older installer.
popd
pause
exit /b %BUILD_RC%
:fail
popd
:location
pause
exit /b 1
