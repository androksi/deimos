# Both sources, switching source while running, stop, close, reopen with remembered choices.
. "$PSScriptRoot\ui.ps1"
$dir = "$PSScriptRoot\..\obj\test"; Remove-Item "$dir\settings.json" -ErrorAction SilentlyContinue
function Cue($f, $to) { [IO.File]::WriteAllText("$dir\c.tmp", "$PSScriptRoot\$f"); Move-Item -Force "$dir\c.tmp" "$dir\$to" }
function Open { $script:p = Start-Process "$dir\Deimos.exe" -PassThru; Start-Sleep 4; $script:main = (Get-DeimosWindow $p.Id | Where-Object Title -eq 'Deimos').Handle }
function Listening { for ($i = 0; $i -lt 200 -and (Get-Element $main 'StatusText').Current.Name -ne 'Listening'; $i++) { Start-Sleep -Milliseconds 100 }; (Get-Element $main 'StatusText').Current.Name }
function Pick($n) { (Get-Element $main $n).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Captions { Get-DeimosWindow $p.Id | Where-Object Title -like 'Deimos - *' | ForEach-Object { $r = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$_.Handle); "  [$($_.Title) @ $($_.Rect)] " + (($r.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::Text)))).Current.Name -replace "`n", ' / ') } }
function Kids { @(Get-CimInstance Win32_Process -Filter "Name='deimos-translator.exe'" | Where-Object ParentProcessId -eq $p.Id).Count }
Open; foreach ($l in 'English', 'Russian', 'Spanish', 'French') { Select-ComboItem (Get-Element $main 'AddLanguage') $l; Start-Sleep -Milliseconds 600 }
Invoke-Element (Get-Element $main 'StartButton'); "running: $(Listening)"
Pick 'SourceBoth'; Start-Sleep 1; "after switching to Both: $(Listening)"; Start-Sleep 2; "translators alive: $(Kids)"
Cue 'russian.wav' 'play.txt'; Start-Sleep 1; Cue 'french.wav' 'play-mic.txt'; Start-Sleep 9; Captions
[Win]::Shot($main, "$PSScriptRoot\shots\many.png"); "window: $((Get-DeimosWindow $p.Id | Where-Object Title -eq 'Deimos').Rect)"
Invoke-Element (Get-Element $main 'Remove Spanish'); Start-Sleep 1; "captions after removing Spanish: $(@(Captions).Count)"
Invoke-Element (Get-Element $main 'StartButton'); Start-Sleep 2; "stopped: captions=$(@(Captions).Count) translators=$(Kids) memory=$([int]((Get-Process -Id $p.Id).PrivateMemorySize64/1MB)) MB"
Invoke-Element (Get-Element $main 'StartButton'); "restarted: $(Listening)"
$id = $p.Id; [void]$p.CloseMainWindow(); Start-Sleep 3; "closed: exited=$($p.HasExited) leftover translators=$(@(Get-Process deimos-translator -ErrorAction SilentlyContinue).Count)"
Open; Invoke-Element (Get-Element $main 'StartButton'); "reopened: $(Listening)"; Captions; "both selected: $((Get-Element $main 'SourceBoth').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)"
[void]$p.CloseMainWindow(); Start-Sleep 2; "closed: $($p.HasExited)"
