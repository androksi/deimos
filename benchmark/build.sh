#!/usr/bin/env bash
# Builds bin/Benchmark.exe with the C# compiler that ships with Windows.
cd "$(dirname "$0")"
MSYS_NO_PATHCONV=1 /c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /unsafe /optimize /platform:x64 /codepage:65001 /r:System.Web.Extensions.dll '/out:bin\Benchmark.exe' 'src\Program.cs' 'src\LoopbackCapture.cs' 'src\SherpaOnnx\*.cs' 2>&1 | grep -E 'error' ; ls -l bin/Benchmark.exe
