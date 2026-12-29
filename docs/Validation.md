# OpenDub 1.1.0 verification

Test platform: one Windows x64 workstation, FFmpeg and FFprobe on PATH, .NET 10 desktop runtime bundled. Fixtures used project examples, a local speech test clip and an imported WAV. AI model files and recordings are excluded from the release.

| Check | Evidence |
| --- | --- |
| Project compatibility | The console suite checks v5, a v4 backup, cast, word grouping, 62 take variants, take selection and gain. |
| Media | The demo suite renders portrait video without sound and checks a two-take mix, matching picture and distinct audio. |
| Desktop | UI automation opened Projects, Dawn, Studio, Live Dub and Roles. Window captures cover compact, 16:9 and ultrawide layouts. The first cue in Dawn starts at 0.5 s with a 2.2 s default duration including tail. |
| Recording workflow | A WAV imported in the portable Studio appeared on the track. The preview mix opened. A USB microphone was enumerated. The test did not capture private audio. |
| Project creation | A test MP4 was selected through the New project wizard and a fresh .odub archive was saved automatically. |
| Recovery | A line was approved on a sample project. The next recovery archive contained the approved state in its schema 5 manifest. The packaged portable launcher opened in French and English. Its editor reopened this archive with all 28 words. |
| Analysis | Offline transcription on an RTX 5070 returned 23 words with confidence values after local cuBLAS setup. CPU fallback produced a transcript before cuBLAS was installed. The voice reduction worker produced a 12.63 s AAC bed. |
| Live Dub | Two processes on the same PC rehearsed Signal over loopback. The independent protocol and archive tests cover reconnect, delayed commands, mismatched invitations, other projects, changed timings, repeated imports and role privacy. |
| Updates | Selection and digest tests cover current, earlier, invalid and newer builds. The installed client uses a versioned setup EXE. The portable client has no update client. |

## Repeat the checks

From the repository root with .NET 10, FFmpeg and FFprobe available, run

```powershell
dotnet run --project tests -- demo
dotnet run --project checks/Live
```

Run the installed and portable builds separately as described in [packaging](../setup/README.md). In Studio use a short test WAV before granting microphone access. For live rehearsal see [Live Dub](Live.md).

## Outstanding hardware checks

Measure microphone offset with a wired headset and USB interface across repeated trials. Repeat with Bluetooth. Test a ten-minute capture against a flash and an independent beep reference. Measure drift between separate PCs on a real network before using Live Dub for a timed performance. Loopback exercises the protocol and does not establish a hardware latency guarantee. A clean Windows VM, sustained disk exhaustion and a disconnected hardware input are additional release checks.
