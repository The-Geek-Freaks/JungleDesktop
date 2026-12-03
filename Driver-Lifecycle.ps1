# Pure lifecycle decisions; no system changes.
function Test-JungleHardwareId($hardwareIds) {
 return @($hardwareIds | Where-Object { $_ -ieq 'Root\MttVDD' }).Count -gt 0
}
function Test-JungleRemoval($state,$currentIds,$dirExists,$markerValue,$configHash,$extraFiles) {
 if(@($currentIds | Where-Object { $_ -notin @($state.instanceIds) }).Count -gt 0){throw 'Unrecorded device detected.'}
 if($dirExists){
  if($state.status -in @('installed','reboot-required') -and ($null -eq $markerValue -or $null -eq $configHash)){throw 'Installed configuration or ownership marker missing.'}
  if(-not $state.directoryCreated){throw 'Configuration directory ownership was not recorded.'}
  if($null -ne $markerValue -and $markerValue -ne $state.id){throw 'Ownership marker changed.'}
  if($null -ne $configHash -and $configHash -ne $state.configHash){throw 'Configuration changed.'}
  if(@($extraFiles).Count -gt 0){throw 'Unexpected files in configuration directory.'}
 }
}
function Test-JungleInstall($existingDeviceCount,$configExists,$previousStatus) {
 if($existingDeviceCount -gt 0 -or $configExists){throw 'An existing device or configuration was found.'}
 if($null -ne $previousStatus -and $previousStatus -ne 'removed'){throw 'Existing installation record is not removed.'}
}
function Test-JungleTrustedRules($ownerSid,$protected,$rules,$isRoot) {
 if($ownerSid -notin @('S-1-5-18','S-1-5-32-544')){return $false}
 if($isRoot -and -not $protected){return $false}
 foreach($r in $rules){
  if($r.AccessControlType -eq 'Allow' -and $r.IdentityReference.Value -notin @('S-1-5-18','S-1-5-32-544')){return $false}
 }
 return $true
}
function Assert-JungleTrustedPath($path,[bool]$isRoot=$false) {
 $item=Get-Item -LiteralPath $path -Force -ErrorAction Stop
 if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse point rejected: $path"}
 $acl=Get-Acl -LiteralPath $path
 $owner=(New-Object Security.Principal.NTAccount($acl.Owner)).Translate([Security.Principal.SecurityIdentifier]).Value
 $rules=@($acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier]))
 if(-not (Test-JungleTrustedRules $owner $acl.AreAccessRulesProtected $rules $isRoot)){throw "Unsafe owner or permissions: $path"}
}
function New-JungleDirectorySecurity {
 $acl=New-Object System.Security.AccessControl.DirectorySecurity
 $acl.SetAccessRuleProtection($true,$false)
 $admins=New-Object System.Security.Principal.SecurityIdentifier('S-1-5-32-544')
 $acl.SetOwner($admins)
 foreach($sid in @('S-1-5-18','S-1-5-32-544')){
  $rule=New-Object System.Security.AccessControl.FileSystemAccessRule((New-Object System.Security.Principal.SecurityIdentifier($sid)),'FullControl','ContainerInherit,ObjectInherit','None','Allow')
  $acl.AddAccessRule($rule)
 }
 return $acl
}
