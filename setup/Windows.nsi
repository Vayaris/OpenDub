Unicode true
!ifdef TEST
RequestExecutionLevel user
OutFile "Test-Setup.exe"
!else
RequestExecutionLevel admin
OutFile "OpenDub-v1.1.0-Setup.exe"
!endif
!include "MUI2.nsh"
Name "OpenDub 1.1.0"
InstallDir "$PROGRAMFILES64\OpenDub"
SetCompressor zlib
CRCCheck force
ShowInstDetails show
VIProductVersion "1.1.0.0"
VIAddVersionKey "ProductName" "OpenDub"
VIAddVersionKey "FileDescription" "OpenDub 1.1.0 machine-wide installer"
VIAddVersionKey "FileVersion" "1.1.0"
VIAddVersionKey "LegalCopyright" "OpenDub contributors"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenDub"
!define MUI_ICON "OpenDub.ico"
!define MUI_UNICON "OpenDub.ico"
!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "French"

LangString DesktopLabel ${LANG_ENGLISH} "Create a desktop shortcut"
LangString DesktopLabel ${LANG_FRENCH} "Créer un raccourci sur le bureau"

Function .onInit
!ifndef TEST
    StrCpy $INSTDIR "$PROGRAMFILES64\OpenDub"
!endif
FunctionEnd

Section "OpenDub"
    SectionIn RO
    SetShellVarContext all
    SetRegView 64
    IfFileExists "$INSTDIR\*.*" 0 install
    IfFileExists "$INSTDIR\OpenDub.install" 0 conflict
    IfFileExists "$INSTDIR\Uninstall.exe" install conflict
    conflict:
    MessageBox MB_ICONSTOP|MB_OK "The destination contains an unrelated installation. Move it before continuing." /SD IDOK
    Abort
    install:
    SetOutPath "$INSTDIR"
    SetOverwrite on
    ClearErrors
    IfFileExists "$INSTDIR\OpenDub.exe" 0 unpack
    FileOpen $1 "$INSTDIR\OpenDub.exe" a
    IfErrors held
    FileClose $1
    Goto unpack
    held:
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Close all OpenDub windows before continuing. / Fermez toutes les fenêtres OpenDub avant de continuer." /SD IDCANCEL IDRETRY install
    Abort
    unpack:
    ClearErrors
    File /r /x OpenDub.dll "payload\*.*"
    File "..\installed\OpenDub.dll"
    IfErrors failed
    FileOpen $0 "$INSTDIR\OpenDub.install" w
    FileWrite $0 "v1.1.0"
    FileClose $0
    IfErrors failed
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    IfErrors failed
!ifndef TEST
    CreateShortcut "$SMPROGRAMS\OpenDub.lnk" "$INSTDIR\OpenDub.exe"
    WriteRegStr HKLM "${KEY}" "DisplayName" "OpenDub 1.1.0"
    WriteRegStr HKLM "${KEY}" "DisplayVersion" "1.1.0"
    WriteRegStr HKLM "${KEY}" "DisplayIcon" "$INSTDIR\OpenDub.exe"
    WriteRegStr HKLM "${KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKLM "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegDWORD HKLM "${KEY}" "NoModify" 1
    WriteRegDWORD HKLM "${KEY}" "NoRepair" 1
!endif
    Goto done
    failed:
    MessageBox MB_ICONSTOP|MB_OK "Could not install OpenDub. Check disk space and folder permissions." /SD IDOK
    Abort
    done:
SectionEnd

Section "$(DesktopLabel)" DesktopShortcut
!ifndef TEST
    SetShellVarContext all
    IfFileExists "$DESKTOP\OpenDub.lnk" done
    CreateShortcut "$DESKTOP\OpenDub.lnk" "$INSTDIR\OpenDub.exe"
    IfErrors done
    WriteRegDWORD HKLM "${KEY}" "DesktopShortcut" 1
    done:
!endif
SectionEnd

Section "Uninstall"
    SetShellVarContext all
    SetRegView 64
!ifndef TEST
    ReadRegStr $0 HKLM "${KEY}" "InstallLocation"
    StrCmp $0 "$INSTDIR" 0 skip
    Delete "$SMPROGRAMS\OpenDub.lnk"
    ReadRegDWORD $1 HKLM "${KEY}" "DesktopShortcut"
    StrCmp $1 "1" 0 +2
    Delete "$DESKTOP\OpenDub.lnk"
    DeleteRegKey HKLM "${KEY}"
    skip:
!endif
    Delete "$INSTDIR\OpenDub.install"
    !include "files.nsh"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
