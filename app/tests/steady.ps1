# Checks the text rules that keep captions calm. Optionally replays an EngineTest log: steady.ps1 <log> <language>
Set-Location "$PSScriptRoot\.."; New-Item -ItemType Directory -Force obj\test | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 '/out:obj\test\SteadyTest.exe' tests\SteadyTest.cs src\SteadyText.cs src\PacedText.cs
if ($LASTEXITCODE) { exit 1 }
& .\obj\test\SteadyTest.exe @args; exit $LASTEXITCODE
