# Measures the three test apps one after another and writes results.txt next to the .bat file.
param([string[]]$Apps = @('wpf', 'avalonia', 'tauri'))
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $PSScriptRoot
$log = New-Object Collections.Generic.List[string]
function Say($t) { Write-Host $t; $log.Add($t) }
Add-Type -Namespace Win -Name Power -MemberDefinition '[DllImport("kernel32")] public static extern uint SetThreadExecutionState(uint f);'
[void][Win.Power]::SetThreadExecutionState([uint32]2147483651)  # keep the PC awake while this runs
Say 'MyMail memory test, version 2'
$os = Get-CimInstance Win32_OperatingSystem
Say "$($os.Caption) build $($os.BuildNumber)"
Say "Memory: $([math]::Round($os.TotalVisibleMemorySize / 1MB)) GB, free at start: $([math]::Round($os.FreePhysicalMemory / 1MB, 1)) GB"
Get-CimInstance Win32_VideoController | ForEach-Object { Say "Graphics: $($_.Name) $($_.CurrentHorizontalResolution)x$($_.CurrentVerticalResolution)" }
$id = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
$wv = @("HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\$id", "HKCU:\Software\Microsoft\EdgeUpdate\Clients\$id") |
  Where-Object { Test-Path $_ } | ForEach-Object { (Get-ItemProperty $_).pv } | Select-Object -First 1
Say "WebView2: $(if ($wv) { $wv } else { 'not found' })"
$n = 0
foreach ($app in $Apps) {
  $n++
  Write-Host "`nTest $n of $($Apps.Count) is running (about 4 minutes)..."
  $log.Add("=== $app")
  try {
    & "$PSScriptRoot\measure.ps1" -Exe "$here\apps\$app\memtest-$app.exe" -Data "$here\data" -Out "$here\apps\out" -Name $app -Settle 10 -PacedCount 300 -NoScreenshots 6>&1 |
      ForEach-Object { $log.Add("$_"); Write-Host '.' -NoNewline }
  } catch { Say "FAILED: $($_.Exception.Message)" }
}
[void][Win.Power]::SetThreadExecutionState([uint32]2147483648)
# Nothing personal should be in here, but remove these if an error message carried them.
$text = $log -join "`r`n"
foreach ($p in $here, $env:USERPROFILE, $env:COMPUTERNAME, $env:USERNAME) { if ($p -and $p.Length -gt 2) { $text = $text -replace [regex]::Escape($p), '[removed]' } }
[IO.File]::WriteAllText("$here\results.txt", $text)
Write-Host "`n`nFinished. Please send back the file results.txt from this folder."
