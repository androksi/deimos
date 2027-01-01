param([int]$ProcessId) # a running obj\test\Deimos.exe, built by build-test.ps1
. "$PSScriptRoot\ui.ps1"
function Play($f) { [IO.File]::WriteAllText("$PSScriptRoot\..\obj\test\play.tmp", "$PSScriptRoot\$f"); Move-Item -Force "$PSScriptRoot\..\obj\test\play.tmp" "$PSScriptRoot\..\obj\test\play.txt"; Start-Sleep 5 }
function Shots($tag) { Get-DeimosWindow $ProcessId | Where-Object Title -like 'Deimos - *' | ForEach-Object { [Win]::Shot($_.Handle, "$PSScriptRoot\shots\$tag-$($_.Title.Substring(9)).png") } }
function Texts { Get-DeimosWindow $ProcessId | Where-Object Title -like 'Deimos - *' | ForEach-Object { $r = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$_.Handle); $t = $r.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name }; "  [$($_.Title) @ $($_.Rect)] $($t -join ' | ')" } }
function Status { '  status: ' + (Get-Element $main 'StatusText').Current.Name }
$main = (Get-DeimosWindow $ProcessId | Where-Object Title -eq 'Deimos').Handle
Select-ComboItem (Get-Element $main 'AddLanguage') 'English'; Start-Sleep 1
Select-ComboItem (Get-Element $main 'AddLanguage') 'Russian'; Start-Sleep 1
$sw = [Diagnostics.Stopwatch]::StartNew(); Invoke-Element (Get-Element $main 'StartButton')
while ((Get-Element $main 'StatusText').Current.Name -ne 'Listening' -and $sw.Elapsed.TotalSeconds -lt 60) { Start-Sleep -Milliseconds 100 }
"start -> listening: $([math]::Round($sw.Elapsed.TotalSeconds,1)) s"; Shots 'waiting'
'normal volume:'; Play 'russian.wav'; Start-Sleep 2; Texts; Shots 'russian'; [Win]::Shot($main, "$PSScriptRoot\shots\running.png")
'10% volume:'; Start-Sleep 12; Play 'russian-quiet.wav'; Start-Sleep 2; Texts
'French, model not on disk yet:'; Start-Sleep 11; Play 'french.wav'; Status; $d = 0; while ((Get-Element $main 'StatusText').Current.Name -ne 'Listening' -and $d -lt 60) { Start-Sleep 1; $d++ }; "  downloaded in ~$d s"; Play 'french.wav'; Start-Sleep 2; Texts
'add Spanish while running:'; Select-ComboItem (Get-Element $main 'AddLanguage') 'Spanish'; Start-Sleep 13; Play 'russian.wav'; Start-Sleep 2; Texts
Get-Process Deimos, deimos-translator | Format-Table Name, @{n='PrivateMB';e={[int]($_.PrivateMemorySize64/1MB)}}, CPU | Out-String
