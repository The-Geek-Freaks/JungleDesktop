Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$ErrorActionPreference = 'Stop'
$powerShell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$dependencyDir = Join-Path $env:LOCALAPPDATA 'JungleDesktop\dependencies'
$form = New-Object Windows.Forms.Form
$form.Text = 'JungleDesktop setup'
$form.Size = New-Object Drawing.Size(700, 500)
$form.StartPosition = 'CenterScreen'
$form.MinimumSize = $form.Size
$intro = New-Object Windows.Forms.Label
$intro.Location = New-Object Drawing.Point(18, 15)
$intro.Size = New-Object Drawing.Size(650, 54)
$intro.Text = 'Check the prerequisites, then use the buttons below as needed. Driver installation asks for Windows administrator approval. No restart is automatic.'
$form.Controls.Add($intro)
$status = New-Object Windows.Forms.TextBox
$status.Location = New-Object Drawing.Point(18, 75)
$status.Size = New-Object Drawing.Size(650, 110)
$status.Multiline = $true
$status.ReadOnly = $true
$status.ScrollBars = 'Vertical'
$form.Controls.Add($status)
$note = New-Object Windows.Forms.Label
$note.Location = New-Object Drawing.Point(18, 195)
$note.Size = New-Object Drawing.Size(650, 42)
$note.Text = 'An existing virtual driver is never reinstalled or claimed. Configuration changes your display layout. FFmpeg is installed through Windows Package Manager only when requested.'
$form.Controls.Add($note)
$buttons = @()
function Add-Button($text, $x, $y, $width) {
 $button = New-Object Windows.Forms.Button
 $button.Text = $text; $button.Location = New-Object Drawing.Point($x, $y); $button.Size = New-Object Drawing.Size($width, 38)
 $form.Controls.Add($button); $script:buttons += $button
 return $button
}
$refresh = Add-Button 'Refresh checks' 18 250 155
$download = Add-Button 'Download verified driver files' 185 250 230
$install = Add-Button 'Install virtual driver (UAC)' 427 250 241
$configure = Add-Button 'Configure virtual monitor' 18 300 210
$ffmpeg = Add-Button 'Install FFmpeg with winget' 240 300 220
$launch = Add-Button 'Open JungleDesktop' 472 300 196
$close = Add-Button 'Close' 533 400 135
$script:driverCheckOk = $false
$script:driverCount = 0
$install.Enabled = $false
$script:checkProcess = $null
$script:checkTimer = New-Object Windows.Forms.Timer
$script:checkTimer.Interval = 200
$script:checkTimer.Add_Tick({
 if (-not $script:checkProcess) { return }
 $script:checkProcess.Refresh()
 if ($script:checkProcess.HasExited) {
  $script:checkTimer.Stop()
  try {
   $json = $script:checkOutput.GetAwaiter().GetResult()
   if ($script:checkProcess.ExitCode -ne 0) { throw 'Device query failed.' }
   $result = $json | ConvertFrom-Json -ErrorAction Stop
   $script:driverCount = [int]$result.count; $script:driverCheckOk = $true
   $status.Text = $result.message
  } catch { $status.Text = "Prerequisite check failed: $($_.Exception.Message)" }
  $install.Enabled = $script:driverCheckOk -and $script:driverCount -eq 0
  $script:checkProcess.Dispose(); $script:checkProcess = $null
 } elseif (([DateTime]::UtcNow - $script:checkStarted).TotalSeconds -ge 10) {
  $script:checkTimer.Stop(); try { $script:checkProcess.Kill() } catch {}
  $script:checkProcess.Dispose(); $script:checkProcess = $null
  $status.Text = 'Prerequisite check timed out. Driver installation is disabled. Try Refresh checks.'
 }
})
function Refresh-Status {
 if ($script:checkProcess) { $install.Enabled = $false; return }
 $script:driverCheckOk = $false; $install.Enabled = $false
 $status.Text = 'Checking prerequisites...'
 $scriptText = @'
$ErrorActionPreference = 'Stop'
$found = @(Get-CimInstance Win32_PnPEntity -Filter "PNPClass='Display'" -ErrorAction Stop | Where-Object { @($_.HardwareID | Where-Object { $_ -ieq 'Root\MttVDD' }).Count -gt 0 })
$ff = Get-Command ffmpeg.exe -ErrorAction SilentlyContinue
$ffLink = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links\ffmpeg.exe'
$winget = Get-Command winget.exe -ErrorAction SilentlyContinue
$lines = @(
 $(if ($ff -or (Test-Path -LiteralPath $ffLink) -or (Test-Path -LiteralPath 'tools\ffmpeg.exe')) {'FFmpeg: available.'} else {'FFmpeg: not found on PATH or in WinGet Links.'}),
 $(if ($winget) {'Windows Package Manager: available.'} else {'Windows Package Manager: not found.'}),
 $(if ($found.Count -eq 0) {'Virtual driver: no matching display device detected.'} elseif ($found.Count -eq 1) {"Virtual driver: existing device detected (status: $($found[0].Status)). Supported display modes still need checking."} else {'Virtual driver: multiple matching devices; installation is disabled.'})
)
[PSCustomObject]@{count=$found.Count; message=($lines -join "`r`n")} | ConvertTo-Json -Compress
'@
 $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($scriptText))
 try {
  $info = New-Object Diagnostics.ProcessStartInfo
  $info.FileName = $powerShell; $info.Arguments = "-NoProfile -NonInteractive -EncodedCommand $encoded"
  $info.WorkingDirectory = $PSScriptRoot; $info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.WindowStyle = 'Hidden'
  $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
  $script:checkProcess = [Diagnostics.Process]::Start($info)
  $script:checkOutput = $script:checkProcess.StandardOutput.ReadToEndAsync()
  $script:checkError = $script:checkProcess.StandardError.ReadToEndAsync()
  $script:checkStarted = [DateTime]::UtcNow; $script:checkTimer.Start()
 } catch { $status.Text = "Could not start prerequisite check: $($_.Exception.Message)" }
}
function Run-Action([string]$title, [string]$exe, [string]$arguments, [bool]$elevated = $false) {
 foreach ($b in $buttons) { $b.Enabled = $false }; $form.ControlBox = $false
 $form.Text = "JungleDesktop setup - $title..."
 try {
  $diagnostic = ''
  if ($elevated) {
   $process = Start-Process -FilePath $exe -ArgumentList $arguments -Verb RunAs -WindowStyle Hidden -PassThru
   while (-not $process.HasExited) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 150; $process.Refresh() }
  } else {
   $info = New-Object Diagnostics.ProcessStartInfo
   $info.FileName = $exe; $info.Arguments = $arguments; $info.UseShellExecute = $false
   $info.CreateNoWindow = $true; $info.WindowStyle = 'Hidden'
   $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
   $process = [Diagnostics.Process]::Start($info)
   $readers = @($process.StandardOutput, $process.StandardError)
   $buffers = @((New-Object 'char[]' 1024), (New-Object 'char[]' 1024))
   $pending = @($readers[0].ReadAsync($buffers[0],0,1024), $readers[1].ReadAsync($buffers[1],0,1024))
   $finished = @($false, $false)
   while (-not ($finished[0] -and $finished[1] -and $process.HasExited)) {
    for ($i=0; $i -lt 2; $i++) {
     if (-not $finished[$i] -and $pending[$i].IsCompleted) {
      $count = $pending[$i].GetAwaiter().GetResult()
      if ($count -eq 0) { $finished[$i] = $true }
      else {
       $diagnostic += New-Object string ($buffers[$i], 0, $count)
       if ($diagnostic.Length -gt 4000) { $diagnostic = $diagnostic.Substring($diagnostic.Length - 4000) }
       $pending[$i] = $readers[$i].ReadAsync($buffers[$i],0,1024)
      }
     }
    }
    [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100; $process.Refresh()
   }
  }
  if ($process.ExitCode -ne 0) {
   if ($elevated) { $diagnostic = 'See the driver installation log in ProgramData\JungleDesktop if it was created.' }
   throw "Process exited with code $($process.ExitCode).`r`n$diagnostic"
  }
  [Windows.Forms.MessageBox]::Show("$title completed. Refresh checks to inspect the result.",'JungleDesktop setup') | Out-Null
 } catch { [Windows.Forms.MessageBox]::Show("$title did not complete: $($_.Exception.Message)",'JungleDesktop setup') | Out-Null }
 finally { foreach ($b in $buttons) { $b.Enabled = $true }; $form.ControlBox = $true; $form.Text = 'JungleDesktop setup'; Refresh-Status }
}
$refresh.Add_Click({ Refresh-Status })
$download.Add_Click({ Run-Action 'Driver file download' $powerShell "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'Get-Dependencies.ps1')`"" })
$install.Add_Click({
 if (-not $script:driverCheckOk -or $script:driverCount -ne 0) { [Windows.Forms.MessageBox]::Show('A matching driver exists or the check failed. No driver installation was attempted.','JungleDesktop setup') | Out-Null; return }
 if ([Windows.Forms.MessageBox]::Show('Install the verified virtual display driver? Windows will request administrator approval.','JungleDesktop setup','YesNo','Question') -ne 'Yes') { return }
 $args = "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'Install-Monitor.ps1')`" -Action Install -DependencyDir `"$dependencyDir`""
 Run-Action 'Virtual driver installation' $powerShell $args $true
})
$configure.Add_Click({
 if ([Windows.Forms.MessageBox]::Show('Apply the 1920 x 462 virtual display mode and position it below your primary display?','JungleDesktop setup','YesNo','Question') -ne 'Yes') { return }
 Run-Action 'Monitor configuration' $powerShell "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'Configure-Monitor.ps1')`" -Apply"
})
$ffmpeg.Add_Click({
 $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
 if (-not $winget) { [Windows.Forms.MessageBox]::Show('Windows Package Manager (winget) was not found. Install it from Microsoft and retry.','JungleDesktop setup') | Out-Null; return }
 if ([Windows.Forms.MessageBox]::Show('Install Gyan.FFmpeg from the winget community repository? This downloads software from its publisher and may require approval.','JungleDesktop setup','YesNo','Question') -ne 'Yes') { return }
 Run-Action 'FFmpeg installation' $winget.Source 'install --id Gyan.FFmpeg --exact --source winget --accept-package-agreements --accept-source-agreements'
})
$launch.Add_Click({ Start-Process -FilePath (Join-Path $PSScriptRoot 'JungleDesktop.exe') -WorkingDirectory $PSScriptRoot })
$close.Add_Click({ $form.Close() })
$form.Add_Shown({ Refresh-Status })
$form.Add_FormClosing({ if ($script:checkProcess) { $script:checkTimer.Stop(); try { $script:checkProcess.Kill() } catch {} } })
[void]$form.ShowDialog()
