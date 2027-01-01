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

## Model comparison (same PC, RTX 3050 6 GB)

Speech, 4 threads, time to decode a 3.6 s / 6.4 s clip (`decode --model`):

| Model | Decode time | Private memory |
| --- | --- | --- |
| Redux int4, prepacking on | 0.21 s / 0.35 s | 539 MB |
| Redux int4, prepacking off | 1.03 s / 1.12 s | 618 MB |
| v3 int8 | 0.16 s / 0.26 s | 895 MB |
| Ultra int8 | 0.16 s / 0.26 s | 896 MB |

On these ten clean clips the three models wrote nearly the same text. That Ultra makes fewer mistakes and Redux more comes from their authors' tests, not ours.

Translation, 24 everyday sentences into Portuguese (`src/compare-translators.js`, one caption):

| Model | Median | Slowest |
| --- | --- | --- |
| Firefox Translations (processor) | 0.05 s | 0.49 s |
| Hy-MT3 1.8B Q4_K_M (graphics card) | 0.23 s | 0.33 s |
| Hy-MT3 7B IQ2 (graphics card) | 0.89 s | 1.25 s |

Read side by side, 7B was clearly the most natural and 1.8B usually beat Firefox, with exceptions: it reversed the meaning of one Russian sentence that Firefox got right. This is one reader's judgement of 24 sentences, not a score. On the processor, 1.8B took about 0.5 s.

## Lessons for the app

- Opt out of EcoQoS (`SetProcessInformation`); otherwise decoding can be up to ~10x slower in the background.
- Disable ONNX Runtime spinning and prepacking (`src/ort.config`); spinning alone cost about 30% CPU. Redux int4 is the exception: it needs prepacking, or it is about five times slower.
- Warm up llama.cpp with parallel requests; the first ones on a graphics card took up to 18 s.
- Keep 0.6 s of audio before the detected speech start; the VAD clips the first word.
- WASAPI loopback sends nothing during silence; fill the gap with zeros so phrases end.
- The recognizer does not report the language. It is guessed from the text or chosen by the user.
- Test clips are short, clean sentences. Real live streams (music, several speakers, slang) are not measured yet.
- These tests run the translator on an installed Node.js; the app carries its own copy.
