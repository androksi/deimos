# Many captions never hide the Start button; models can be picked, switched while running and are remembered.
. "$PSScriptRoot\ui.ps1"
$dir = "$PSScriptRoot\..\obj\test"; Remove-Item "$dir\settings.json" -ErrorAction SilentlyContinue
function Cue($f) { [IO.File]::WriteAllText("$dir\c.tmp", "$PSScriptRoot\$f"); Move-Item -Force "$dir\c.tmp" "$dir\play.txt" }
function Open { $script:p = Start-Process "$dir\Deimos.exe" -PassThru; Start-Sleep 4; $script:main = (Get-DeimosWindow $p.Id | Where-Object Title -eq 'Deimos').Handle }
function Status { (Get-Element $main 'StatusText').Current.Name }
function Listening { $sw = [Diagnostics.Stopwatch]::StartNew(); Start-Sleep -Milliseconds 500; while ((Status) -ne 'Listening' -and $sw.Elapsed.TotalSeconds -lt 90) { Start-Sleep -Milliseconds 100 }; "$(Status) after $([math]::Round($sw.Elapsed.TotalSeconds,1)) s" }
function Captions { Get-DeimosWindow $p.Id | Where-Object Title -like 'Deimos - *' | ForEach-Object { $r = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$_.Handle); "  [$($_.Title)] " + (($r.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::Text)))).Current.Name -replace "`n", ' / ') } }
function Servers { @(Get-CimInstance Win32_Process -Filter "Name='llama-server.exe'" | Where-Object CommandLine -like '*obj\test*').Count }
function StartInView { $b = (Get-Element $main 'StartButton').Current; $w = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main).Current.BoundingRectangle; "window $($w.Height) px high, Start button visible: $(-not $b.IsOffscreen -and $b.BoundingRectangle.Bottom -le $w.Bottom)" }
Open; [Win]::Shot($main, "$PSScriptRoot\shots\models-start.png"); StartInView
foreach ($l in 'English', 'Russian', 'Spanish', 'French', 'German', 'Italian', 'Japanese', 'Korean', 'Polish', 'Ukrainian', 'Chinese (Simplified)', 'Arabic', 'Hindi', 'Turkish') { Select-ComboItem (Get-Element $main 'AddLanguage') $l }
Start-Sleep 1; StartInView; [Win]::Shot($main, "$PSScriptRoot\shots\models-many.png")
foreach ($l in 'French', 'German', 'Italian', 'Japanese', 'Korean', 'Polish', 'Ukrainian', 'Chinese (Simplified)', 'Arabic', 'Hindi', 'Turkish', 'Russian') { Invoke-Element (Get-Element $main "Remove $l"); Start-Sleep -Milliseconds 250 }
Select-ComboItem (Get-Element $main 'SpeechModel') 'Precise'; Select-ComboItem (Get-Element $main 'TranslationModel') 'Strong'
Invoke-Element (Get-Element $main 'StartButton'); "Precise + Strong: $(Listening)"; Cue 'russian.wav'; Start-Sleep 7; Captions
foreach ($m in 'Strongest', 'Light', 'Strong') { Select-ComboItem (Get-Element $main 'TranslationModel') $m; "switched to ${m}: $(Listening)"; "  servers running: $(Servers)"; Cue 'russian.wav'; Start-Sleep 9; Captions }
Invoke-Element (Get-Element $main 'StartButton'); Start-Sleep 2; "stopped, servers running: $(Servers)"
Invoke-Element (Get-Element $main 'StartButton'); Start-Sleep -Milliseconds 1500; [void]$p.CloseMainWindow(); "closed while loading: $($p.WaitForExit(9000)) exit code $($p.ExitCode)"; Start-Sleep 1; "servers left: $(Servers)"
Open; foreach ($n in 'SpeechModel', 'TranslationModel') { "remembered ${n}: " + (Get-Element $main $n).GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name }
[void]$p.CloseMainWindow(); "closed: $($p.WaitForExit(9000)) exit code $($p.ExitCode)"
