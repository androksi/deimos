<div align="center">

<img src="docs/icon.png" width="128" alt="Deimos icon: a globe linking two speech bubbles in different languages">

# Deimos

**Live translated captions for anything your PC is playing.**

Free, private and offline. One file, no installation.

![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-17181A?style=flat-square)
![Single exe, 41 MB](https://img.shields.io/badge/single%20.exe-41%20MB-17181A?style=flat-square)
![Runs offline](https://img.shields.io/badge/runs-offline-FFD23F?style=flat-square)

</div>

![The Deimos control window next to three live captions, in Portuguese, English and Spanish](docs/screenshot.png)

Someone is streaming in Russian and you only speak Portuguese. Open Deimos, press **Start captions**, and read along. Add more languages and each one gets its own caption box.

## Features

- **Hears your PC or your microphone**, or both at once. No virtual cables or browser extensions.
- **As many captions as you like.** Each language is a plain black box that you drag and resize, and it stays on top of your video.
- **Captions appear while people talk**, and correct themselves as the sentence unfolds.
- **Easy to follow.** The newest phrase stands out from the ones before it, and words flow in one by one once their wording settles, instead of flickering.
- **Detects the spoken language**, or lets you choose it.
- **Nothing leaves your PC.** There is no account, no API key and no usage fee. The internet is only used to download models.
- **Pick your models.** Light ones run on any PC without a graphics card; stronger ones translate more naturally.

## Getting started

1. Download `Deimos.exe` from the [latest release](https://github.com/androksi/deimos/releases/latest) and open it.
2. Check **My language** and add any other languages you want to see.
3. Press **Start captions**.

The first start downloads the speech model (488 MB) and the translation models you need (15-55 MB each), then takes about a minute to unpack them. After that it works offline.

> [!TIP]
> Know what language is being spoken? Choose it under **Language being spoken**. It is more reliable than automatic detection.

> [!NOTE]
> The program is not code-signed yet, so Windows may show a "Windows protected your PC" notice the first time.

## Models

Choose them at the top of the window. Anything missing downloads when captions start, and an interrupted strong model continues where it stopped.

| Speech model | Good for | Download | Memory |
| --- | --- | --- | --- |
| Light (Parakeet Redux) | Saving memory; makes more mistakes | 182 MB | 0.5 GB |
| **Standard** (Parakeet v3) | Most PCs; the default | 488 MB | 0.9 GB |
| Precise (Parakeet Ultra) | Fewest mistakes overall, also with noise | 488 MB | 0.9 GB |

| Translation model | Good for | Download | Memory | Time per caption |
| --- | --- | --- | --- | --- |
| **Light** (Firefox Translations) | Any PC; the default. Takes slang literally | 15-55 MB per language | 0.2 GB | 0.05 s |
| Strong (Hy-MT3 1.8B) | More natural, better with slang | 1.4 GB | 1.7 GB of graphics memory | 0.2 s |
| Strongest (Hy-MT3 7B) | The most natural; updates less often | 3.9 GB | 4.5 GB of graphics memory | 0.9 s |

Times were measured on an RTX 3050 6 GB laptop. Without a suitable graphics card the strong models run on the processor, which is slower. They also need Microsoft's [Visual C++ Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe), which most PCs already have.

## Languages

**Understands 25 spoken languages:** Bulgarian, Croatian, Czech, Danish, Dutch, English, Estonian, Finnish, French, German, Greek, Hungarian, Italian, Latvian, Lithuanian, Maltese, Polish, Portuguese, Romanian, Russian, Slovak, Slovenian, Spanish, Swedish and Ukrainian.

**Writes captions in more than 50**, including Arabic, Chinese, Hindi, Japanese, Korean and Turkish.

## How it works

```mermaid
flowchart LR
    A[PC sound or microphone] --> B[Voice detector<br/>Silero VAD]
    B --> C[Speech to text<br/>Parakeet]
    C --> D[Translation<br/>Firefox Translations or Hy-MT3]
    D --> E[Caption boxes]
```

The Light translation model goes through English, so Russian to Portuguese is really Russian to English to Portuguese. English is translated once and reused for every caption. The strong models translate directly.

## Performance

Measured on an Intel i5-13450HX laptop, using the default models, the processor only and short, clean recordings:

| | Result |
| --- | --- |
| Spoken word to translation | 0.5-0.75 s typical, about 2 s worst case |
| Extra wait until the wording settles | about 1 s on average, 3.6 s at most in a 38 s clip, plus up to 0.8 s as words flow in |
| Processor use | 3-10% of the PC |
| Memory | about 1.2 GB with one caption, 1.5 GB with three |

Details are in [benchmark/README.md](benchmark/README.md).

## Known limits

- Music, slang and people talking over each other lower the accuracy.
- The Light translation model often translates idioms word for word. The stronger ones do it less, but still make mistakes.
- PCs with 8 GB of memory may feel tight.
- Captions may not show over games in exclusive fullscreen. Use borderless mode.

## Building from source

You only need Windows and PowerShell. The C# compiler that ships with Windows does the rest.

```powershell
powershell -ExecutionPolicy Bypass -File app\tools\fetch-engine.ps1
powershell -ExecutionPolicy Bypass -File app\build.ps1
```

The first command downloads the engine files from their official sources and checks them. The second creates `app\dist\Deimos.exe`.

To publish a version, add `docs/release-notes/<tag>.md` and push the tag. GitHub builds the exe and creates the release.

<details>
<summary><b>Project layout and tests</b></summary>

| Path | What is in it |
| --- | --- |
| `app/src` | The app: windows, audio capture, caption engine, model downloads |
| `app/engine` | Files packed into the exe, including the translation process |
| `app/tools` | Scripts for the engine download, model catalog, icon and screenshots |
| `app/tests` | Interface, audio and first-run checks |
| `benchmark` | The speed and quality tests behind the numbers above |

Models are stored in `%LOCALAPPDATA%\Deimos`, or next to the exe if a `models` folder exists there.

To run the interface tests:

1. Put downloaded models in `app/obj/test/models`.
2. Put the Russian and French clips from sherpa-onnx's [`spoken-language-identification-test-wavs`](https://github.com/k2-fsa/sherpa-onnx/releases/tag/asr-models) in `app/tests`, named `russian.wav` and `french.wav`.
3. Run `app/tests/build-test.ps1`, which builds the same app with sound coming from files, then `app/tests/lifecycle.ps1` and `app/tests/models.ps1`. The second one needs the models it switches between.
4. `app/tests/steady.ps1` checks the caption text rules and needs no models. `app/tests/readable.ps1` photographs captions during long speech; give it any long English clip (16 kHz mono WAV) as `app/tests/long-english.wav`.

</details>

## Credits

Deimos stands on excellent open work:

| Project | Used for | License |
| --- | --- | --- |
| [Parakeet TDT 0.6b v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) by NVIDIA | Speech recognition model | CC BY 4.0 |
| [Parakeet Ultra](https://huggingface.co/moondream/parakeet-ultra) and [Redux](https://huggingface.co/moondream/parakeet-redux) by Moondream | Precise and Light speech models | CC BY 4.0 |
| [Hy-MT3](https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF) by Tencent | Strong translation models | Apache-2.0 |
| [llama.cpp](https://github.com/ggml-org/llama.cpp) | Running the strong translation models | MIT |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Speech engine; its C# bindings in `SherpaOnnx/` were adapted to C# 5 | Apache-2.0 |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | Running the models | MIT |
| [Silero VAD](https://github.com/snakers4/silero-vad) | Voice detection | MIT |
| [Firefox Translations](https://github.com/mozilla/translations) and Bergamot by Mozilla | Translation models and engine | MPL 2.0 |
| [Node.js](https://nodejs.org) | Hosting the translation engine | MIT |
