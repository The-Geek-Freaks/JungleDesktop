@echo off
set "JD_SCRIPT=%~dp0Install-Monitor.ps1"
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath 'powershell.exe' -Verb RunAs -Wait -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -NoExit -File \"' + $env:JD_SCRIPT + '\" -Action Remove')"
