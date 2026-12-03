param([ValidateSet('Install','Remove')][string]$Action='Install',[string]$DependencyDir=(Join-Path $env:LOCALAPPDATA 'JungleDesktop\dependencies'))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Driver-Lifecycle.ps1')
if(-not ([Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltinRole]::Administrator))){throw 'Run as administrator using the provided launcher.'}
$stateDir=Join-Path $env:ProgramData 'JungleDesktop'
$statePath=Join-Path $stateDir 'driver-install.json'
$configDir=Join-Path $env:SystemDrive 'VirtualDisplayDriver'
$config=Join-Path $configDir 'vdd_settings.xml'
$marker=Join-Path $configDir 'JungleDesktop-owner.txt'
function Save-State($state){
 if(Test-Path -LiteralPath $statePath){Assert-JungleTrustedPath $statePath}
 $state | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $statePath -Encoding UTF8
 $acl=Get-Acl -LiteralPath $statePath
 $acl.SetOwner((New-Object System.Security.Principal.SecurityIdentifier('S-1-5-32-544')))
 Set-Acl -LiteralPath $statePath -AclObject $acl
 Assert-JungleTrustedPath $statePath
}
function Devices {
 $result=@()
 foreach($dev in @(Get-PnpDevice -Class Display -ErrorAction Stop)) {
  $prop=Get-PnpDeviceProperty -InstanceId $dev.InstanceId -KeyName 'DEVPKEY_Device_HardwareIds' -ErrorAction Stop
  if(Test-JungleHardwareId @($prop.Data)){$result+=$dev}
  elseif($dev.FriendlyName -eq 'Virtual Display Driver'){throw 'A similarly named display has a different hardware ID; inspect it before proceeding.'}
 }
 return $result
}
$hashes=@{
 'MttVDD.inf'='2CB2BBF71A3174BC37E5E12BE245EB8B767B6B3AAC0AB2B36DA55CCC61F943B9'
 'MttVDD.cat'='EE3501E3120210E16CF198B57CAC55B23F4AD41A58F597199D99C47D6A5F5AC8'
 'MttVDD.dll'='B0E39E6EA01171F1DCA7B047D09100400F40883CE6A4FE1B37EB80AC095D7828'
 'nefconc.exe'='6AAE68269FC7BF3C2EC7B932B7D36248200E1F421513D6770E5F85DEBC89588A'
}
function Check-Dependencies($dir){
 foreach($name in $hashes.Keys){if((Get-FileHash -LiteralPath (Join-Path $dir $name) -Algorithm SHA256).Hash -ne $hashes[$name]){throw "Dependency checksum mismatch: $name"}}
 foreach($name in @('MttVDD.cat','MttVDD.dll','nefconc.exe')){
  $sig=Get-AuthenticodeSignature -LiteralPath (Join-Path $dir $name)
  $subject=if($name -eq 'nefconc.exe'){'CN=Nefarius Software Solutions e.U.'}else{'CN=SignPath Foundation'}
  if($sig.Status -ne 'Valid' -or -not $sig.SignerCertificate.Subject.StartsWith($subject+',')){throw "Invalid signature or signer: $name"}
 }
}
if($Action -eq 'Install'){
 Test-JungleInstall @(Devices).Count (Test-Path -LiteralPath $configDir) $null
 Check-Dependencies $DependencyDir
 if(Test-Path -LiteralPath $stateDir){
  Assert-JungleTrustedPath $stateDir $true
  if(Test-Path -LiteralPath $statePath){Assert-JungleTrustedPath $statePath}
  if(-not(Test-Path -LiteralPath $statePath)){throw 'Unrecognized driver record directory; inspect it before proceeding.'}
  $previous=Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
  Test-JungleInstall 0 $false $previous.status
  # Retain one prior record and log; overwrite only our fixed history files.
  $history=Join-Path $stateDir 'previous-install.json';if(Test-Path -LiteralPath $history){Assert-JungleTrustedPath $history}
  Copy-Item -LiteralPath $statePath -Destination $history -Force
  $historyAcl=Get-Acl -LiteralPath $history;$historyAcl.SetOwner((New-Object Security.Principal.SecurityIdentifier('S-1-5-32-544')));Set-Acl -LiteralPath $history -AclObject $historyAcl
  $log=Join-Path $stateDir 'install.log';$oldLog=Join-Path $stateDir 'previous-install.log'
  if(Test-Path -LiteralPath $log){Assert-JungleTrustedPath $log;if(Test-Path -LiteralPath $oldLog){Assert-JungleTrustedPath $oldLog};Copy-Item -LiteralPath $log -Destination $oldLog -Force;$oldAcl=Get-Acl -LiteralPath $oldLog;$oldAcl.SetOwner((New-Object Security.Principal.SecurityIdentifier('S-1-5-32-544')));Set-Acl -LiteralPath $oldLog -AclObject $oldAcl}
 } else {
  $acl=New-JungleDirectorySecurity
  [IO.Directory]::CreateDirectory($stateDir,$acl) | Out-Null
  Assert-JungleTrustedPath $stateDir $true
 }
 $state=@{id=[guid]::NewGuid().ToString();status='starting';instanceIds=@();created=(Get-Date).ToString('o');configHash=(Get-FileHash (Join-Path $PSScriptRoot 'vdd_settings.xml')).Hash;directoryCreated=$false;exitCode=$null}
 Save-State $state
 try {
  $staged=Join-Path $stateDir ('dependencies-'+$state.id)
  if(Test-Path -LiteralPath $staged){throw 'Unexpected staging path.'}
  [IO.Directory]::CreateDirectory($staged,(New-JungleDirectorySecurity)) | Out-Null
  Assert-JungleTrustedPath $staged $true
  foreach($name in $hashes.Keys){Copy-Item -LiteralPath (Join-Path $DependencyDir $name) -Destination (Join-Path $staged $name);$file=Join-Path $staged $name;$acl=Get-Acl -LiteralPath $file;$acl.SetOwner((New-Object Security.Principal.SecurityIdentifier('S-1-5-32-544')));Set-Acl -LiteralPath $file -AclObject $acl;Assert-JungleTrustedPath $file}
  Check-Dependencies $staged
  New-Item -ItemType Directory -Path $configDir | Out-Null
  $state.directoryCreated=$true;Save-State $state
  Set-Content -LiteralPath $marker -Value $state.id -Encoding ASCII
  Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'vdd_settings.xml') -Destination $config
  if((Get-FileHash -LiteralPath $config).Hash -ne $state.configHash){throw 'Configuration copy failed verification.'}
  $state.status='installing';Save-State $state
  Assert-JungleTrustedPath $stateDir $true;Assert-JungleTrustedPath $staged $true
  foreach($name in $hashes.Keys){Assert-JungleTrustedPath (Join-Path $staged $name)}
  Check-Dependencies $staged
  & (Join-Path $staged 'nefconc.exe') install (Join-Path $staged 'MttVDD.inf') 'Root\MttVDD' --no-duplicates 2>&1 | Out-File (Join-Path $stateDir 'install.log') -Encoding UTF8
  $state.exitCode=$LASTEXITCODE
  $logAcl=Get-Acl -LiteralPath (Join-Path $stateDir 'install.log');$logAcl.SetOwner((New-Object Security.Principal.SecurityIdentifier('S-1-5-32-544')));Set-Acl -LiteralPath (Join-Path $stateDir 'install.log') -AclObject $logAcl
  $found=@(Devices); $state.instanceIds=@($found | ForEach-Object InstanceId);Save-State $state
  if($state.exitCode -notin @(0,3010) -or $found.Count -ne 1){throw 'Installation did not produce exactly one expected hardware ID. The record was retained for safe recovery.'}
  $state.status=if($state.exitCode -eq 3010){'reboot-required'}else{'installed'};Save-State $state
  Write-Host "Driver installed ($($state.status)). Run Configure-Monitor.ps1 -Apply after the device appears."
 } catch {
  $attemptedInstall=($state.status -eq 'installing')
  $state.status='failed';$state.error=$_.Exception.Message
  if($attemptedInstall){try {$state.instanceIds=@(Devices | ForEach-Object InstanceId)} catch {$state.error+='; device enumeration failed; inspect manually'}}
  Save-State $state; throw
 } finally {
  if($staged -and (Test-Path -LiteralPath $staged)){
   try {
    Assert-JungleTrustedPath $stateDir $true;Assert-JungleTrustedPath $staged $true
    foreach($name in $hashes.Keys){$file=Join-Path $staged $name;if(Test-Path -LiteralPath $file){Assert-JungleTrustedPath $file;Remove-Item -LiteralPath $file}}
    if(@(Get-ChildItem -LiteralPath $staged -Force).Count -eq 0){Remove-Item -LiteralPath $staged}
   } catch {Write-Warning "Could not safely remove staging files in $staged`: $($_.Exception.Message)"}
  }
 }
} else {
 if(-not(Test-Path -LiteralPath $statePath)){throw 'No ownership record; nothing will be removed.'}
 Assert-JungleTrustedPath $stateDir $true;Assert-JungleTrustedPath $statePath
 $state=Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
 if($state.status -eq 'removed'){Write-Host 'Already removed.';return}
 $current=@(Devices);$dirExists=Test-Path -LiteralPath $configDir
 $markerValue=if(Test-Path -LiteralPath $marker){(Get-Content -LiteralPath $marker -Raw).Trim()}else{$null}
 $currentHash=if(Test-Path -LiteralPath $config){(Get-FileHash -LiteralPath $config).Hash}else{$null}
 $extra=if($dirExists){@(Get-ChildItem -LiteralPath $configDir -Force | Where-Object Name -NotIn @('vdd_settings.xml','JungleDesktop-owner.txt'))}else{@()}
 Test-JungleRemoval $state @($current | ForEach-Object InstanceId) $dirExists $markerValue $currentHash $extra
 foreach($device in $current){
  & "$env:SystemRoot\System32\pnputil.exe" /remove-device $device.InstanceId
  if($LASTEXITCODE -notin @(0,3010)){throw "Device removal failed: $LASTEXITCODE"}
 }
 if(Test-Path -LiteralPath $config){Remove-Item -LiteralPath $config}
 if(Test-Path -LiteralPath $marker){Remove-Item -LiteralPath $marker}
 if($dirExists){Remove-Item -LiteralPath $configDir}
 $state.status='removed';Save-State $state
 Write-Host 'Recorded device and unchanged owned configuration removed. The Windows driver package may remain in the driver store.'
}
