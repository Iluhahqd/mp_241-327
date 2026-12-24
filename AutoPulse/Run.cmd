@echo off
setlocal
pushd "%~dp0.."
powershell.exe -NoProfile -File ".vscode\dotnet-win.ps1" run --project "AutoPulse/src/AutoPulse.Desktop" --configuration Release
if errorlevel 1 pause
popd
