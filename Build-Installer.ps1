param([string]$Compiler)
$ErrorActionPreference = 'Stop'
if (-not $Compiler) {
 $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
 if ($command) { $Compiler = $command.Source }
 else {
  $Compiler = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe", "$env:ProgramFiles\Inno Setup 7\ISCC.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
 }
}
if (-not $Compiler -or -not (Test-Path -LiteralPath $Compiler)) { throw 'Inno Setup compiler not found. Install Inno Setup or pass -Compiler with the full ISCC.exe path.' }
& $Compiler (Join-Path $PSScriptRoot 'installer\windows\JungleDesktop.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }
