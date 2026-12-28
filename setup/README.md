# Packaging the Windows preview

Run the publish commands in the repository README. Use a clean staging directory, add the README, component notices and applicable dependency licenses, then run these commands from the repository root with Python 3.12 or later and the Windows .NET Framework compiler installed.

```powershell
py -3.12 setup/pack.py dist/OpenDub-V1-win-x64
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /out:dist\OpenDub-Setup.exe .\setup\Setup.cs Package.cs
```

The script generates a ZIP, its checksum and a temporary Package.cs used by the installer. Recompile the helper whenever the ZIP changes. The installer expects the unmodified ZIP beside it. It verifies the embedded checksum and extracts into a new directory without replacing an existing installation. This is a local extraction helper, not a signed system installer.
