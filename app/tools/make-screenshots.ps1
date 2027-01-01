# Takes the README pictures from the running test build (obj\test\Deimos.exe, see tests\build-test.ps1).
$ErrorActionPreference = 'Stop'
$app = Split-Path $PSScriptRoot; . "$app\tests\ui.ps1"; $dir = "$app\obj\test"; $docs = (Resolve-Path "$app\..\docs").Path
Remove-Item "$dir\settings.json" -ErrorAction SilentlyContinue
$p = Start-Process "$dir\Deimos.exe" -PassThru; Start-Sleep 4
$main = (Get-DeimosWindow $p.Id | Where-Object Title -eq 'Deimos').Handle
foreach ($l in 'English', 'Spanish') { Select-ComboItem (Get-Element $main 'AddLanguage') $l; Start-Sleep -Milliseconds 700 }
Start-Sleep 1; [Win]::Shot($main, "$dir\main.png")
Invoke-Element (Get-Element $main 'StartButton')
while ((Get-Element $main 'StatusText').Current.Name -ne 'Listening') { Start-Sleep -Milliseconds 200 }
[IO.File]::WriteAllText("$dir\c.tmp", "$app\tests\russian.wav"); Move-Item -Force "$dir\c.tmp" "$dir\play.txt"; Start-Sleep 7
$shots = foreach ($l in 'Portuguese', 'English', 'Spanish') { $f = "$dir\$l.png"; [Win]::Shot((Get-DeimosWindow $p.Id | Where-Object Title -eq "Deimos - $l").Handle, $f); $f }
[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); [void]$p.WaitForExit(8000)

$m = [Drawing.Image]::FromFile("$dir\main.png"); $w = 1640; $h = $m.Height + 120
$b = New-Object Drawing.Bitmap $w, $h; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'
$g.Clear([Drawing.Color]::FromArgb(255, 58, 84, 92))
$g.DrawImage($m, 60, 60, $m.Width, $m.Height)
$x = 60 + $m.Width + 50; $cw = $w - $x - 60; $y = 60
$font = New-Object Drawing.Font 'Segoe UI', 15; $pale = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 214, 226, 229))
$total = 0; foreach ($f in $shots) { $i = [Drawing.Image]::FromFile($f); $total += $i.Height * $cw / $i.Width + 24; $i.Dispose() }
$y = ($h - $total) / 2
foreach ($f in $shots) { $i = [Drawing.Image]::FromFile($f); $ch = $i.Height * $cw / $i.Width; $g.DrawImage($i, [single]$x, [single]$y, [single]$cw, [single]$ch); $y += $ch + 24; $i.Dispose() }
$b.Save("$docs\screenshot.png"); $g.Dispose(); $b.Dispose(); $m.Dispose()
