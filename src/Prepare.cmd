@echo off
setlocal
echo OpenDub V1 preview - Windows x64
echo This installs missing Python 3.12 and FFmpeg via WinGet.
echo Local speech and separation packages will be installed on first use.
choice /M "Proceed"
if errorlevel 2 exit /b
py -3.12 --version >nul 2>nul
if errorlevel 1 winget install --id Python.Python.3.12 -e
where ffmpeg >nul 2>nul
if errorlevel 1 winget install --id Gyan.FFmpeg -e
echo Check messages above. Restart Windows if PATH has not refreshed.
pause
