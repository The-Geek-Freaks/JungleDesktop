$ErrorActionPreference='Stop'
$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'JungleDesktop.lnk'
if(Test-Path -LiteralPath $link){$shell=New-Object -ComObject WScript.Shell;$shortcut=$shell.CreateShortcut($link);if($shortcut.TargetPath -ne (Join-Path $PSScriptRoot 'JungleDesktop.exe')){throw 'The shortcut points to a different installation; it was not removed.'};Remove-Item -LiteralPath $link}
Write-Host 'Startup shortcut removed.'
