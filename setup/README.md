# Windows packaging

Use the self-contained Windows x64 publish commands in the main README. Stage the portable application and Bridge with the README, component notices, and dependency licenses. Use an empty staging directory. Never include personal data or local model caches. Run from the repository root with Python 3.12+, NSIS 3 on PATH, .NET 10 SDK and the Windows .NET Framework compiler.

```powershell
dotnet publish src -c Release -r win-x64 --self-contained true -p:Installed=true -p:DebugType=None -o dist/installed
New-Item -ItemType Directory dist/package
Set-Location dist/package
py -3.12 ../../setup/pack.py ../OpenDub-v1.1.0-win-x64
py -3.12 -m zipfile -e ../OpenDub-v1.1.0-win-x64.zip payload
py -3.12 ../../setup/manifest.py ../OpenDub-v1.1.0-win-x64.zip
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:../../src/OpenDub.ico /codepage:65001 /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /resource:..\OpenDub-v1.1.0-win-x64.zip,Payload /resource:manifest.txt,Manifest /out:OpenDub-v1.1.0-Portable.exe ..\..\setup\Portable.cs Package.cs
Copy-Item ../../setup/Windows.nsi,../../src/OpenDub.ico .
makensis /INPUTCHARSET UTF8 Windows.nsi
../../setup/test-updates.ps1 ../installed payload
```

Use PowerShell 7.6+ for the last command. Check exit codes before continuing. The installer uses the same payload with the installed build of OpenDub.dll. Build both editions from the same runtime and dependencies. For isolated tests, compile with `makensis /DTEST Windows.nsi` and run the test installer with `/S /D=<absolute empty test path>`. This disables elevation, registry writes and shortcuts. The production installer targets 64-bit Program Files and requires administrator approval.

Build with the dependency licenses supplied by the corresponding .NET runtime. For NSIS 3.05 the French.nlf translation must match its declared code page (1252). Check the French text in the components page before release.

## Release contract

Publish a stable GitHub release on Vayaris/OpenDub with a numeric tag like `V1.1.0` and an asset named exactly `OpenDub-V1.1.0-Setup.exe`. Update currentRelease in src/Updates.cs, the project version, installer metadata, portable extraction directory and package names together. Keep the installation path, marker and uninstall registry key stable. Publish both EXEs and their checksums. The installed client considers up to 100 recent releases and skips drafts, prereleases and missing or invalid SHA-256 metadata. V1 is treated as 1.0.0. The portable client is compiled without update code.

The original V1 tag predates standalone packaging. Setup.cs is the retired ZIP extraction helper.
