# Photographs captions during long, continuous speech, at a large and a small text size. Needs any long clip as long-english.wav.
. "$PSScriptRoot\ui.ps1"
$dir = "$PSScriptRoot\..\obj\test"
foreach ($case in @(@('large', 26, 0, 0), @('small', 14, 563, 136))) {
  $tag, $size, $w, $h = $case
  [IO.File]::WriteAllText("$dir\settings.json", "{""Native"":""pt"",""Captions"":[{""Language"":""pt"",""Left"":60,""Top"":60,""Width"":$w,""Height"":$h}],""Source"":""pc"",""TextSize"":$size,""Background"":0.75}")
  $p = Start-Process "$dir\Deimos.exe" -PassThru; Start-Sleep 4; $main = (Get-DeimosWindow $p.Id | Where-Object Title -eq 'Deimos').Handle
  Invoke-Element (Get-Element $main 'StartButton')
  for ($i = 0; $i -lt 300 -and (Get-Element $main 'StatusText').Current.Name -ne 'Listening'; $i++) { Start-Sleep -Milliseconds 100 }
  $box = (Get-DeimosWindow $p.Id | Where-Object Title -like 'Deimos - *').Handle
  [IO.File]::WriteAllText("$dir\c.tmp", "$PSScriptRoot\long-english.wav"); Move-Item -Force "$dir\c.tmp" "$dir\play.txt"; $clock = [Diagnostics.Stopwatch]::StartNew(); "== $tag"
  for ($n = 1; $n -le 13; $n++) { while ($clock.Elapsed.TotalSeconds -lt $n * 3) { Start-Sleep -Milliseconds 50 }; [Win]::Shot($box, "$PSScriptRoot\shots\$tag-$($n * 3)s.png"); "  $($n * 3)s  " + (Get-CaptionText $box) }
  [void]$p.CloseMainWindow(); "closed: $($p.WaitForExit(9000)) exit code $($p.ExitCode)"
}
