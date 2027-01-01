# Deimos benchmark

Offline live captions: speech recognition (Parakeet TDT 0.6b v3, sherpa-onnx) plus translation (Firefox Translations models).

- `build.sh` builds `bin/Benchmark.exe` with the C# compiler that ships with Windows.
- `downloads/` holds models and official libraries; `results/` holds the logs of each run.
- Modes: `decode` (speed per file), `stream` (WAV files fed in real time), `loopback` (captures the PC's sound).

## Results (i5-13450HX, CPU only, 4 threads, 2027-01-01)

| Run | Word lag median / p90 | Final caption after phrase end (median) | CPU (whole PC) | Private memory |
| --- | --- | --- | --- | --- |
| ru/es/pt/en, 3 caption languages | 0.49 s / 1.14 s | 0.78 s | 4.9% | 1.5 GB |
| PC sound, ru -> pt | 0.62 s / 1.39 s | 0.89 s | 3.1% | 1.2 GB |
| Continuous es -> pt | 0.75 s / 1.25 s | 0.98 s | 9.5% | 1.4 GB |

## Lessons for the app

- Opt out of EcoQoS (`SetProcessInformation`); otherwise decoding can be up to ~10x slower in the background.
- Disable ONNX Runtime spinning and prepacking (`src/ort.config`); spinning alone cost about 30% CPU.
- Keep 0.6 s of audio before the detected speech start; the VAD clips the first word.
- WASAPI loopback sends nothing during silence; fill the gap with zeros so phrases end.
- The recognizer does not report the language. It is guessed from the text or chosen by the user.
- Test clips are short, clean sentences. Real live streams (music, several speakers, slang) are not measured yet.
- These tests run the translator on an installed Node.js; the app carries its own copy.
