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
- **Detects the spoken language**, or lets you choose it.
- **Nothing leaves your PC.** There is no account, no API key and no usage fee. The internet is only used to download models.
- **Light on the processor.** It needs no graphics card.

## Getting started

1. Download `Deimos.exe` from the [latest release](https://github.com/androksi/deimos/releases/latest) and open it.
2. Check **My language** and add any other languages you want to see.
3. Press **Start captions**.

The first start downloads the speech model (488 MB) and the translation models you need (15-55 MB each), then takes about a minute to unpack them. After that it works offline.

> [!TIP]
> Know what language is being spoken? Choose it under **Language being spoken**. It is more reliable than automatic detection.

> [!NOTE]
> The program is not code-signed yet, so Windows may show a "Windows protected your PC" notice the first time.

## Languages

**Understands 25 spoken languages:** Bulgarian, Croatian, Czech, Danish, Dutch, English, Estonian, Finnish, French, German, Greek, Hungarian, Italian, Latvian, Lithuanian, Maltese, Polish, Portuguese, Romanian, Russian, Slovak, Slovenian, Spanish, Swedish and Ukrainian.

**Writes captions in more than 50**, including Arabic, Chinese, Hindi, Japanese, Korean and Turkish.

## How it works

```mermaid
flowchart LR
    A[PC sound or microphone] --> B[Voice detector<br/>Silero VAD]
    B --> C[Speech to text<br/>Parakeet TDT v3]
    C --> D[Translation<br/>Firefox Translations]
    D --> E[Caption boxes]
```

Translations go through English, so Russian to Portuguese is really Russian to English to Portuguese. English is translated once and reused for every caption.

## Performance

Measured on an Intel i5-13450HX laptop, using the processor only and short, clean recordings:

| | Result |
| --- | --- |
| Spoken word to translated caption | 0.5-0.75 s typical, about 2 s worst case |
| Processor use | 3-10% of the PC |
| Memory | about 1.2 GB with one caption, 1.5 GB with three |

Details are in [benchmark/README.md](benchmark/README.md).

## Known limits

- Music, slang and people talking over each other lower the accuracy.
- Idioms are often translated word for word.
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
3. Run `app/tests/build-test.ps1`, which builds the same app with sound coming from files, then `app/tests/lifecycle.ps1`.

</details>

## Credits

Deimos stands on excellent open work:

| Project | Used for | License |
| --- | --- | --- |
| [Parakeet TDT 0.6b v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) by NVIDIA | Speech recognition model | CC BY 4.0 |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Speech engine; its C# bindings in `SherpaOnnx/` were adapted to C# 5 | Apache-2.0 |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | Running the models | MIT |
| [Silero VAD](https://github.com/snakers4/silero-vad) | Voice detection | MIT |
| [Firefox Translations](https://github.com/mozilla/translations) and Bergamot by Mozilla | Translation models and engine | MPL 2.0 |
| [Node.js](https://nodejs.org) | Hosting the translation engine | MIT |
