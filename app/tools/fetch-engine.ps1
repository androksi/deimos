# Downloads the engine files that are too large for git, from their official sources, and checks each one.
param([string]$OutDir = "$PSScriptRoot\..\engine")
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
New-Item -ItemType Directory -Force $OutDir | Out-Null; $OutDir = (Resolve-Path $OutDir).Path
$sherpa = 'https://github.com/k2-fsa/sherpa-onnx/releases/download'
$lib = 'sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-no-tts-lib'
$files = @(
  @{ Name = 'deimos-translator.exe'; Url = 'https://nodejs.org/dist/v22.12.0/win-x64/node.exe'; Sha = 'b3b117a08ee61efee09e6fd523ab33c0c018da1b570bde08e4fd914dc1170ed6' }
  @{ Name = 'bergamot.wasm'; Url = 'https://firefox-settings-attachments.cdn.mozilla.net/main-workspace/translations-wasm/05082c31-aee8-4249-9e01-c1865afd7520.wasm'; Sha = 'a3a89d9ad0a4ed8f27bf3e403701b23f5709816f6376438503f2fa5b0182c2dc' }
  @{ Name = 'silero_vad.onnx'; Url = "$sherpa/asr-models/silero_vad.onnx"; Sha = '9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6' }
  @{ Name = 'onnxruntime.dll'; Archive = $true; Sha = '7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25' }
  @{ Name = 'sherpa-onnx-c-api.dll'; Archive = $true; Sha = '7040c4df0b2ef8aceed05e63e5ed97fc23377122b84a6b86798695f879dac57e' }
)
function Test-Sha($Path, $Sha) { (Test-Path $Path) -and (Get-FileHash $Path -Algorithm SHA256).Hash -eq $Sha }
$tmp = Join-Path ([IO.Path]::GetTempPath()) "deimos-engine-$PID"; New-Item -ItemType Directory $tmp | Out-Null
try {
  foreach ($f in $files) {
    $to = Join-Path $OutDir $f.Name
    if (Test-Sha $to $f.Sha) { "ok          $($f.Name)"; continue }
    $from = Join-Path $tmp $f.Name
    if ($f.Archive) {
      if (-not (Test-Path "$tmp\lib.tar.bz2")) {
        Invoke-WebRequest "$sherpa/v2.0.4/$lib.tar.bz2" -OutFile "$tmp\lib.tar.bz2" -UseBasicParsing
        & "$env:WINDIR\System32\tar.exe" -xf "$tmp\lib.tar.bz2" -C $tmp; if ($LASTEXITCODE) { throw 'Could not unpack sherpa-onnx.' }
      }
      $from = "$tmp\$lib\lib\$($f.Name)"
    } else { Invoke-WebRequest $f.Url -OutFile $from -UseBasicParsing }
    if (-not (Test-Sha $from $f.Sha)) { throw "$($f.Name) does not match the expected file." }
    Copy-Item $from $to -Force; "downloaded  $($f.Name)"
  }
} finally { Remove-Item -Recurse -Force $tmp }
