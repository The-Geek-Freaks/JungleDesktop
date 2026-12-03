$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'JungleDesktop.exe'
if(-not(Test-Path -LiteralPath $exe)){throw 'JungleDesktop.exe is missing. Build or extract the release first.'}
$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'JungleDesktop.lnk'
$shell=New-Object -ComObject WScript.Shell
if(Test-Path -LiteralPath $link){$existing=$shell.CreateShortcut($link);if($existing.TargetPath -ne $exe){throw 'A different JungleDesktop startup shortcut exists; it was not changed.'}}
$shortcut=$shell.CreateShortcut($link);$shortcut.TargetPath=$exe;$shortcut.Arguments='--autostart --tray';$shortcut.WorkingDirectory=$PSScriptRoot;$shortcut.Save()
Write-Host 'JungleDesktop will start after this user signs in.'
