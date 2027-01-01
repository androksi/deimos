. "$PSScriptRoot\ui.ps1"
$p = Start-Process "$PSScriptRoot\..\dist\Deimos.exe" -PassThru; Start-Sleep 4
if ($p.HasExited) { "exited $($p.ExitCode)"; exit 1 }
$w = Get-DeimosWindow $p.Id; $w | Format-Table | Out-String
[Win]::Shot(($w | Where-Object Title -eq 'Deimos').Handle, "$PSScriptRoot\shots\start.png")
[Windows.Automation.AutomationElement]::FromHandle([IntPtr](($w | Where-Object Title -eq "Deimos").Handle)).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); "opened and closed: $($p.WaitForExit(8000))"
