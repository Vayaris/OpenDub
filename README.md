# OpenDub

**Make a dubbing track from a video, rehearse it against the picture, and record your own lines.** OpenDub is a Windows desktop editor with English and French interfaces. It works locally, without an OpenDub account.

[Windows installer](https://github.com/Vayaris/OpenDub/releases/download/v1.1.0/OpenDub-v1.1.0-Setup.exe) · [Portable EXE](https://github.com/Vayaris/OpenDub/releases/download/v1.1.0/OpenDub-v1.1.0-Portable.exe) · [Release notes and checksums](https://github.com/Vayaris/OpenDub/releases/tag/v1.1.0) · [Compact window](docs/compact.png)

![OpenDub showing two speakers, a scrolling dialogue band, a waveform and word-level timing controls](docs/editor.png)

## Recording and collaboration in 1.1

![The Projects screen with favorites, search and a sample scene](docs/projects.png)

1. Select **New project** to choose a video. Pick manual preparation for an empty timeline, guided to configure generation or automatic for transcription and voice reduction. Drop a file to open it directly. Right-click a recent project to duplicate or rename it.
2. Open **Roles** to assign actors, filter dialogue, split a line at the selected word or approve a line. A pause of at least 750 ms starts a new line for that role. Words with low transcription confidence appear in amber. Review suggested edits and keep the original or approve the replacement.
3. In **Studio**, choose a role and a cue. Rehearse with the picture and dialogue band. Set a lead-in, use headphones, choose a microphone and choose a folder for WAVs. The optional calibration plays beeps. Check latency with your own setup before starting a long session.
4. Choose a take with the star for each cue. Audition A/B, adjust timing and gain, drag clips and use M or S to mute or solo. Preview the mix, then export it from Studio. Save the project to keep takes and choices.
5. For a friend, open **Live Dub**. Share a role project manually and review their returned .odtakes bundle. For rehearsal, the experimental session connects one host and one guest on a private IPv4 network. Only control events travel over the link. Use a separate voice call for conversation. [Read the session and privacy guide](docs/Live.md).

![Studio with picture, dialogue, input and mix controls](docs/studio.png)

**Project recovery.** Preferences controls full recovery copies (45 seconds by default after edits). Long media can require substantial free disk space. After an unexpected exit, use **Recover project** and save a copy. Changes since the last completed copy can be lost. Finish recording and save before leaving. Older editors cannot open schema 5 files. Keep a copy of the original project for users on 1.0.1.

## What is a rythmo band?

The strip below the picture shows words moving towards a fixed red line. Start speaking when a word reaches the line. A stretched word gives you more time to say it. Each role has its own row, so two actors can read overlapping dialogue.

### Start a project

Choose **New project** to select a video or drop it onto the Projects screen. Choose the project name, location and preparation mode. Ctrl+S saves changes. Ctrl+Shift+S saves a copy. Use **Open project** for existing projects or select a recent file. Click the OpenDub mark in the editor to return to Projects without closing your work.

For a guided first look, choose **Open sample · Dawn**. Press Space, follow Eli and Mae, then double-click a word in the dialogue list to rehearse it again. The sample never opens automatically.

## Install on Windows

Choose one Windows x64 download. Both EXEs include OpenDub, the .NET runtime, two sample projects and the optional MCP bridge. Neither needs a separate ZIP. These builds are unsigned.

| Edition | How to run it | Updates |
| --- | --- | --- |
| [Windows installer](https://github.com/Vayaris/OpenDub/releases/download/v1.1.0/OpenDub-v1.1.0-Setup.exe) | Approve the administrator prompt. Setup installs to `%ProgramFiles%\OpenDub` for all users. Leave **Create a desktop shortcut** checked for a desktop icon, or launch from Start. | Checks GitHub at startup. Accept a newer stable release to download it. Exit OpenDub to run setup and approve the Windows prompt. |
| [Portable EXE](https://github.com/Vayaris/OpenDub/releases/download/v1.1.0/OpenDub-v1.1.0-Portable.exe) | Save in a short, writable path. Run it to extract and launch the adjacent `OpenDub-v1.1.0-Portable` folder. Keep the folder with the EXE. | Manual only. Download each new portable EXE into a fresh folder. Keep your projects and copy your old `Data` folder if needed. |

The installed app stores preferences, recent paths and model data under `%LOCALAPPDATA%\OpenDub\Data`. To check manually, right-click **Guide** and choose **Check for updates** or use **•••** in a compact window. The check contacts the public GitHub releases API. It sends no project content. Downloads are verified against the SHA-256 digest on GitHub. If offline, you can continue editing. Remove the app from Windows **Installed apps**. Your user data stays in place.

**Upgrading from 1.0.1** — Accept the download in OpenDub and close the app when prompted. Approve Windows elevation and complete setup. The update preserves per-user data.

### First run

1. For media import, waveforms and export, install **FFmpeg and FFprobe** on PATH. Use a build with the `ass` filter and `libx264`. For transcription or voice reduction, also install **Python 3.12** with the Windows Python launcher.
2. The included `Prepare.cmd` offers to install missing prerequisites through WinGet after confirmation. Skip it if you manage dependencies yourself. Restart the app after installation.
3. Start `OpenDub.exe`. To switch languages, click **EN** or **FR** and restart. In a narrow window, use **•••** and choose the other language. You can also launch with `--en` or `--fr` for one session.

To verify a download in PowerShell, compare the result below with the release checksum file.

```powershell
Get-FileHash .\OpenDub-v1.1.0-Setup.exe -Algorithm SHA256
```

## From video to dub

1. **Open a video.** Drag in MP4, MKV, AVI, MOV or WebM, or use **Open**. Choose an audio stream when prompted. Compatible MP4 inputs play directly. Other inputs are converted locally to H.264/AAC. Keep your original file.
2. **Generate or edit manually.** Choose **Generate** to transcribe, reduce voices, or do both. Select the spoken language if detection gets it wrong. Start with `base` for speed or try `small` for a second pass. Speech is transcribed in its original language.
3. **Review the words.** Select a word, correct the text, assign a role, and click **Apply**. Drag edges on the timeline or use **Set in** and **Set out** at the playhead. **Lock / unlock** protects corrections during another transcription. To split a word, place the playhead at the desired time and the text caret at the split point. **Merge** joins the next word on the same role.
4. **Rehearse.** Select a word, enable **Loop**, and adjust playback speed. Use the band settings beside the speed control to change scrolling speed, reading line, height, typeface and colors. **Reduced** switches between the original and the processed soundtrack. Voice reduction may leave speech behind or remove effects.
5. **Record or import takes.** Open **Studio**, select a role and line, then choose a local input or import a WAV. Record a second version for A/B playback. Importing the same WAV twice is blocked.
6. **Save the project** with Ctrl+S. Choose a working folder outside the app directory. Saving over an existing project keeps a timestamped backup. You can reopen it from **Open**.

### Choose the right output

| Goal | Command | Result |
| --- | --- | --- |
| Practice with the original dialogue | Export with Reduced off | MP4 with picture, band and original sound |
| Practice against the background | Export with Reduced on | MP4 with the processed soundtrack |
| Share both rehearsal versions | Export → Original and reduced voices | Two MP4s using the same encoded video |
| Send lines to actors | Export → Script folders by role | Timed text and cue metadata per role |
| Watch the finished dub | Studio → choose takes → Export video mix | Source picture without the band, selected takes and the reduced soundtrack if available |

Rehearsal exports use 1920 × 1080 H.264/AAC at 24, 25, 30 or 60 fps, with an optional three-second countdown. CPU encoding is the default. NVIDIA NVENC is optional and can fall back to CPU. Playback speed does not alter export timing. For the finished dub, select only one version of each take unless you intend to layer them. Without a reduced soundtrack the mix contains only the selected takes.

## Shortcuts and window sizes

| Control | Action |
| --- | --- |
| Space | Play or pause outside text fields |
| F11 or double-click the picture | Toggle full-screen preview |
| Esc | Return to the editor |
| Left / Right in full screen | Seek five seconds |
| Mouse wheel / Shift + wheel on the timeline | Zoom / pan |
| Ctrl+Z / Ctrl+Y | Undo / redo edits before saving |
| Ctrl+S | Save a project |

The editor adapts to small windows and ultrawide desktops. Full-screen playback centers the 16:9 composition without stretching it. Controls move into **•••** when space is limited.

## Local processing and privacy

- The first AI job asks for permission to fetch packages and model files. Transcription uses the CPU by default. AI models offers optional NVIDIA cuBLAS installation for compatible CUDA systems. If CUDA fails to initialize, Whisper retries on the CPU. Voice reduction still uses the CPU. The normal Windows build uses a virtual environment under `%LOCALAPPDATA%\OpenDub\venv` and stores model files in `Data` beside the portable executable or in `%LOCALAPPDATA%\OpenDub\Data` for installed copies. Allow enough disk space for downloaded weights, temporary audio and project backups.
- **Generate → Check models and hardware** checks the expected weights for base, small, speaker grouping and voice reduction. A missing optional model is normal before first use. Manual timing does not require an AI model.
- Speaker grouping is experimental. Choose one to eight voices and review assignments manually. Short turns and overlapping dialogue are particularly difficult.
- OpenDub does not upload media for its built-in analysis. The optional [MCP bridge](docs/MCP.md) can provide project information to a client you authorize. That client may forward data to another service.
- Recent file paths are stored in `Data/recent.json`. Clearing the list does not remove projects. Before deleting the application folder, move any projects or recordings you stored there.

## Project files

An `.odub` file is a ZIP archive with a JSON manifest, SHA-256 media hashes, word timing in microseconds, roles, locks and layout. The reader supports a master MP4 (schema 1), a second MP4 (2), a separate M4A (3), embedded WAV takes (4) and cast, line and mix data (5). Older editors may not read newer schemas. Converted inputs embed the converted video.

Limits include 24 hours per project, 8 GiB per main media file, 24 roles and 512 WAV files of up to 256 MiB each. Saving a backup duplicates media. Backups and actor exports may contain private material. Recovery archives may also contain the entire project. Store them on a drive with enough free space.

## Release qualification

[Open the test report](docs/Validation.md) for reproduction steps, the hardware that was exercised and the checks that require a second machine or recording equipment.

[Validation notes](docs/Validation.md) include test coverage and remaining hardware checks.

## Build and test

Use Windows x64, the .NET 10 SDK and FFmpeg/FFprobe on PATH. The test suite uses the included fixtures and a temporary directory. Python is only needed for speech jobs and the optional packaging script.

```powershell
git clone https://github.com/Vayaris/OpenDub.git
Set-Location OpenDub
dotnet build src -c Release
dotnet run --project tests -- demo
dotnet run --project checks/Live
dotnet publish src -c Release -r win-x64 --self-contained true -o dist/OpenDub-v1.1.0-win-x64
dotnet restore bridge --locked-mode
dotnet publish bridge -c Release --no-restore -o dist/OpenDub-v1.1.0-win-x64/Bridge
```

The desktop app is in `src/`, the local stdio connector in `bridge/`, and the Windows packaging scripts in `setup/`. See [packaging notes](setup/README.md) and [third-party notices](THIRD_PARTY_NOTICES.md).

## Troubleshooting

- **No waveform or export fails:** check `ffmpeg -version`, `ffprobe -version`, and `ffmpeg -filters` in a new terminal. Check available disk space.
- **Speech setup fails:** verify `py -3.12 --version`, internet access for the first download and write permissions for the data folder. Retry with a short, clearly spoken clip.
- **Roles are mixed up:** set the expected speaker count, correct the assignments and lock reviewed words.
- **Voice recording is out of sync:** use the take offset controls in 10 ms steps. Automatic hardware latency calibration is not available in V1.

## Live Dub testing

Windows tests covered two instances on one computer, clock messages, reconnects and role exchange. We still need measurements on separate physical machines and different audio interfaces. Microphone latency depends on your hardware. Check timing before a performance. The installed app checks GitHub for newer stable builds unless disabled in Preferences. Portable builds use manual downloads.

## Feedback and rights

[Report an issue](https://github.com/Vayaris/OpenDub/issues) with your Windows version, display scale, source codecs, steps to reproduce and expected behavior. Use a synthetic sample whenever possible. Do not attach private recordings or project files containing personal data.

Use media and voices you have permission to process and share. No project-wide license has been selected yet. Third-party components retain their own licenses. This project is independent of other projects named OpenDub.
