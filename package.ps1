param([string]$OutputPath=(Join-Path $PSScriptRoot 'JungleDesktop-1.0.1-windows-x64.zip'))
$ErrorActionPreference='Stop'
$files=@('JungleDesktop.exe','Setup-Wizard.ps1','README.md','LICENSE','THIRD_PARTY_NOTICES.md','CONTRIBUTING.md','docs\performance.md','Get-Dependencies.ps1','Install-Monitor.ps1','Driver-Lifecycle.ps1','Configure-Monitor.ps1','Setup-Monitor.cmd','Remove-Monitor.cmd','Enable-Autostart.ps1','Disable-Autostart.ps1','vdd_settings.xml','assets\hero.png','assets\before-after.png','assets\how-it-works.png','driver\LICENSE-nefcon.txt','driver\LICENSE-Virtual-Display-Driver.txt','driver\provenance.json')
foreach($file in $files){if(-not(Test-Path -LiteralPath (Join-Path $PSScriptRoot $file) -PathType Leaf)){throw "Missing release file: $file"}}
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$full=[IO.Path]::GetFullPath($OutputPath)
if(Test-Path -LiteralPath $full){throw "Output already exists: $full"}
$zip=[IO.Compression.ZipFile]::Open($full,[IO.Compression.ZipArchiveMode]::Create)
try {foreach($file in $files){[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot $file),($file -replace '\\','/')) | Out-Null}} finally {$zip.Dispose()}
Write-Host "Created $full"
