@echo off
set "JD_SCRIPT=%~dp0Install-Monitor.ps1"
set "JD_DEPS=%LOCALAPPDATA%\JungleDesktop\dependencies"
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath 'powershell.exe' -Verb RunAs -Wait -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -NoExit -File \"' + $env:JD_SCRIPT + '\" -DependencyDir \"' + $env:JD_DEPS + '\"')"
