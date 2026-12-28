# Components and attribution

OpenDub is an independent Windows application. No license for the original application code has been selected. This notice does not grant rights to third-party assets.

- [Caveat](https://github.com/google/fonts/tree/main/ofl/caveat), Copyright 2014 The Caveat Project Authors, is bundled under the [SIL Open Font License 1.1](src/Caveat-OFL.txt).
- Microsoft .NET 10 and Windows Desktop Runtime are included with the self-contained Windows distribution. See the licenses and notices in the distribution's licenses folder.
- The optional MCP bridge uses the [C# MCP SDK](https://github.com/modelcontextprotocol/csharp-sdk) and Microsoft.Extensions.Hosting. Resolved dependencies are recorded in [packages.lock.json](bridge/packages.lock.json).
- Dawn is a synthetic practice scene with procedural artwork and dialogue synthesized with Windows speech voices. Signal is a timing fixture with test tones. The repository does not include personal recordings or commercial video clips.

## Separately installed components

FFmpeg and FFprobe are external tools. The optional helper uses WinGet to obtain [Gyan FFmpeg](https://www.gyan.dev/ffmpeg/builds/) and [Python](https://www.python.org/). Check the licenses of the builds you use.

Speech analysis uses [faster-whisper](https://github.com/SYSTRAN/faster-whisper), ONNX Runtime, SciPy and sherpa-onnx. Model files are downloaded separately when requested. Review the model providers' terms before use or redistribution.

- [Systran Whisper base](https://huggingface.co/Systran/faster-whisper-base) and [small](https://huggingface.co/Systran/faster-whisper-small), with optional tiny and medium variants.
- [UVR MDX-Net Inst HQ 3](https://github.com/TRvlvr/model_repo/releases/tag/all_public_uvr_models) for voice attenuation.
- [3D-Speaker CAM++](https://github.com/k2-fsa/sherpa-onnx/releases/tag/speaker-recongition-models) for experimental voice grouping.

The public Windows ZIP does not bundle FFmpeg, Python, the Python packages or model weights.
