# Builds obj\test\Deimos.exe: the same app, but its sound comes from WAV files instead of the PC.
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\..\build.ps1" -Out 'obj\test\Deimos.exe' -Sources (@('tests\FakeAudio.cs') + (Get-ChildItem "$PSScriptRoot\..\src\*.cs" -Exclude Audio.cs).FullName)
