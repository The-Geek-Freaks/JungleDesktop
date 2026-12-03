$ErrorActionPreference = 'Stop'
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /optimize+ /out:"$PSScriptRoot\JungleDesktop.exe" /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Web.Extensions.dll "$PSScriptRoot\src\JungleDesktop.cs"
if ($LASTEXITCODE -ne 0) { throw "Compiler failed: $LASTEXITCODE" }
