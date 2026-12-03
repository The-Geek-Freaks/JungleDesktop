$ErrorActionPreference='Stop'
$target=Join-Path $env:LOCALAPPDATA 'JungleDesktop\dependencies'
$temp=Join-Path ([IO.Path]::GetTempPath()) ('JungleDesktop-'+[guid]::NewGuid().ToString('N'))
try {
 New-Item -ItemType Directory -Path $temp -Force | Out-Null
 $items=@(
  @{url='https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-x64.Driver.Only.zip';hash='9238068c6288e05445381e7bfb111d71e1a554d44f5f9293d5156d181c83c066';dir='vdd'},
  @{url='https://github.com/nefarius/nefcon/releases/download/v1.21.1/nefcon_v1.21.1.zip';hash='28292f4b1417484db6ad23c47ffc18ea99d3de3bdb3bbbe60c8ed11703a3780a';dir='nefcon'}
 )
 foreach($item in $items){
  $zip=Join-Path $temp ($item.dir+'.zip'); Invoke-WebRequest -Uri $item.url -OutFile $zip -UseBasicParsing
  if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $item.hash){throw "Checksum mismatch: $($item.dir)"}
  Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $temp $item.dir)
 }
 $files=@{}
 foreach($name in @('MttVDD.inf','MttVDD.cat','MttVDD.dll','nefconc.exe')){
  $matches=@(Get-ChildItem -LiteralPath $temp -Recurse -File -Filter $name | Where-Object { if($name -eq 'nefconc.exe'){ $_.FullName -match '(?i)(amd64|x64)' } else {$true} })
  if($matches.Count -ne 1){throw "Expected one x64 $name, found $($matches.Count)"}; $files[$name]=$matches[0].FullName
 }
 foreach($name in @('MttVDD.cat','MttVDD.dll','nefconc.exe')){
  $sig=Get-AuthenticodeSignature -LiteralPath $files[$name]
  $subject=if($name -eq 'nefconc.exe'){'CN=Nefarius Software Solutions e.U.'}else{'CN=SignPath Foundation'}
  if($sig.Status -ne 'Valid' -or -not $sig.SignerCertificate.Subject.StartsWith($subject+',')){throw "Invalid signature or unexpected signer: $name"}
 }
 New-Item -ItemType Directory -Path $target -Force | Out-Null
 foreach($name in $files.Keys){Copy-Item -LiteralPath $files[$name] -Destination (Join-Path $target $name) -Force}
 Write-Host "Verified dependencies saved to $target"
} finally {
 if(Test-Path -LiteralPath $temp){
  $resolved=[IO.Path]::GetFullPath($temp)
  $allowed=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
  $entry=Get-Item -LiteralPath $resolved
  if(-not $resolved.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase) -or $entry.Name -notmatch '^JungleDesktop-[0-9a-f]{32}$' -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Refusing cleanup outside the owned download directory.'}
  Remove-Item -LiteralPath $resolved -Recurse -Force
 }
}
