; Nema Papira - per-user installer. No administrator rights needed.
Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!define APP "Nema Papira"
!define EXE "NemaPapira.exe"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\NemaPapira"

Name "${APP}"
OutFile "NemaPapira-Setup.exe"
RequestExecutionLevel user          ; install just for me, no UAC prompt
InstallDir "$LOCALAPPDATA\NemaPapira"
InstallDirRegKey HKCU "Software\NemaPapira" "InstallDir"
SetCompressor /SOLID lzma
ShowInstDetails show
ShowUninstDetails show
BrandingText "${APP}"
!define MUI_ICON "app.ico"
!define MUI_UNICON "app.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Start ${APP} now"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; --- stop any running copy of this app or the old Paper Out Sound ---
!macro StopRunning
  nsExec::Exec 'taskkill /IM "${EXE}" /F'
  nsExec::Exec 'taskkill /IM "PaperOutSound.exe" /F'
  Sleep 800
!macroend

Section "Install"
  !insertmacro StopRunning

  ; remove the old prototype if it is here, so there are not two tray icons
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "PaperOutSound"
  RMDir /r "$LOCALAPPDATA\PaperOutSound"

  SetOutPath "$INSTDIR"
  File "${EXE}"
  SetOutPath "$INSTDIR\Sounds"
  File "/oname=default.mp3" "default.mp3"

  ; uninstaller + its own helper the app can call
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  FileOpen $0 "$INSTDIR\uninstall.cmd" w
  FileWrite $0 '@echo off$\r$\nstart "" "$INSTDIR\uninstall.exe" /S$\r$\n'
  FileClose $0

  ; Start Menu shortcut
  CreateShortCut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0

  ; start automatically every logon (the app also ensures this on first run)
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "NemaPapira" '"$INSTDIR\${EXE}"'
  WriteRegStr HKCU "Software\NemaPapira" "InstallDir" "$INSTDIR"

  ; show up in Settings > Apps so it can be uninstalled the normal way
  WriteRegStr HKCU "${KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "2.0.0"
  WriteRegStr HKCU "${KEY}" "Publisher" "${APP}"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" "$0"
SectionEnd

Section "Uninstall"
  !insertmacro StopRunning
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "NemaPapira"
  DeleteRegKey HKCU "${KEY}"
  DeleteRegKey HKCU "Software\NemaPapira"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\uninstall.cmd"
  Delete "$INSTDIR\history.txt"
  RMDir /r "$INSTDIR\Sounds"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
