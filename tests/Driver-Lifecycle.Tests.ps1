$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\Driver-Lifecycle.ps1')
function Assert($condition,$name){if(-not $condition){throw "FAIL: $name"};Write-Host "PASS: $name"}
function Reject([scriptblock]$action,$name){$failed=$false;try{& $action}catch{$failed=$true};Assert $failed $name}
Assert (Test-JungleHardwareId @('ROOT\MTTVDD','ROOT\OTHER')) 'hardware ID matches independent of instance ID ROOT\DISPLAY\0000'
Assert (-not (Test-JungleHardwareId @('ROOT\OTHER'))) 'unrelated hardware rejected'
Test-JungleInstall 0 $false 'removed';Write-Host 'PASS: reinstall after removal'
Reject {Test-JungleInstall 1 $false 'removed'} 'pre-existing device blocks reinstall'
Reject {Test-JungleInstall 0 $true 'removed'} 'pre-existing config blocks reinstall'
Reject {Test-JungleInstall 0 $false 'failed'} 'unfinished prior install blocks reinstall'
$s=@{id='owned';status='failed';directoryCreated=$true;configHash='HASH';instanceIds=@('ROOT\DISPLAY\0000')}
Test-JungleRemoval $s @('ROOT\DISPLAY\0000') $true 'owned' 'HASH' @();Write-Host 'PASS: owned installed device/config'
Test-JungleRemoval $s @() $true $null $null @();Write-Host 'PASS: owned empty partial directory'
Test-JungleRemoval $s @() $true 'owned' 'HASH' @();Write-Host 'PASS: owned config-only partial install'
Reject {Test-JungleRemoval $s @('ROOT\DISPLAY\0001') $true 'owned' 'HASH' @()} 'unrecorded instance rejected'
Reject {Test-JungleRemoval $s @() $true 'foreign' 'HASH' @()} 'changed marker rejected'
Reject {Test-JungleRemoval $s @() $true 'owned' 'CHANGED' @()} 'changed configuration rejected'
Reject {Test-JungleRemoval $s @() $true 'owned' 'HASH' @('other')} 'unexpected file rejected'
$s.status='installed';Reject {Test-JungleRemoval $s @() $true $null 'HASH' @()} 'missing marker on complete install rejected'
$s.status='failed';$s.directoryCreated=$false;Reject {Test-JungleRemoval $s @() $true $null $null @()} 'unrecorded directory rejected'
$allowAdmins=[pscustomobject]@{AccessControlType='Allow';IdentityReference=[pscustomobject]@{Value='S-1-5-32-544'}}
$allowSystem=[pscustomobject]@{AccessControlType='Allow';IdentityReference=[pscustomobject]@{Value='S-1-5-18'}}
$allowUsers=[pscustomobject]@{AccessControlType='Allow';IdentityReference=[pscustomobject]@{Value='S-1-5-32-545'}}
Assert (Test-JungleTrustedRules 'S-1-5-32-544' $true @($allowAdmins,$allowSystem) $true) 'protected administrator-owned state accepted'
Assert (-not (Test-JungleTrustedRules 'S-1-5-21-1' $true @($allowAdmins) $true)) 'untrusted owner rejected'
Assert (-not (Test-JungleTrustedRules 'S-1-5-32-544' $false @($allowAdmins) $true)) 'unprotected root ACL rejected'
Assert (-not (Test-JungleTrustedRules 'S-1-5-32-544' $true @($allowAdmins,$allowUsers) $true)) 'standard-user access rejected'
$acl=New-JungleDirectorySecurity
Assert ($acl.AreAccessRulesProtected) 'constructed ACL is protected'
Assert ($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -eq 'S-1-5-32-544') 'constructed owner is administrators'
Assert (Test-JungleTrustedRules $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value $acl.AreAccessRulesProtected @($acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) $true) 'constructed ACL contains only trusted entries'
$probe=Join-Path ([IO.Path]::GetTempPath()) ('JungleDesktop-acl-test-'+[guid]::NewGuid().ToString('N'))
try {
 New-Item -ItemType Directory -Path $probe | Out-Null
 Reject {Assert-JungleTrustedPath $probe $true} 'real user-owned disposable directory rejected'
} finally {if(Test-Path -LiteralPath $probe){Remove-Item -LiteralPath $probe -Force};if(Test-Path -LiteralPath $probe){throw 'Disposable ACL test directory was not removed'}}
