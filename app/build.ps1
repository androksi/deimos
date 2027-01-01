# Builds dist\Deimos.exe with the C# compiler that ships with Windows.
param([string]$Out = 'dist\Deimos.exe', [string[]]$Sources = @('src\*.cs'))
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Force obj, (Split-Path $Out) | Out-Null

if (-not (Test-Path engine\deimos-translator.exe)) { throw 'Run tools\fetch-engine.ps1 first.' }

$zip = "$PSScriptRoot\obj\engine.zip"
if (-not (Test-Path $zip) -or (Get-ChildItem engine | Where-Object { $_.LastWriteTime -gt (Get-Item $zip).LastWriteTime })) {
  if (Test-Path $zip) { Remove-Item $zip }
  [IO.Compression.ZipFile]::CreateFromDirectory("$PSScriptRoot\engine", $zip, 'Optimal', $false)
}

$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /unsafe /optimize /target:winexe /platform:x64 /codepage:65001 /nowarn:1591,0169,0649 `
  /lib:"$fw\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationTypes.dll /r:UIAutomationProvider.dll /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
  /win32manifest:src\app.manifest /win32icon:src\deimos.ico /resource:src\MainWindow.xaml,MainWindow.xaml /resource:src\catalog.json,catalog.json /resource:obj\engine.zip,engine.zip `
  "/out:$Out" $Sources src\SherpaOnnx\*.cs
if ($LASTEXITCODE) { exit 1 }
'{0:N1} MB' -f ((Get-Item $Out).Length / 1MB)
