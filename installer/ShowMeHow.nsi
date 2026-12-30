; Installs for the current user only, so Windows never asks for an administrator.
; Build with installer\build.ps1, which passes VERSION.
Unicode true
!ifndef VERSION
  !error "Run installer\build.ps1 instead of building this file directly."
!endif
!include MUI2.nsh
!include LogicLib.nsh

!define APP "ShowMeHow"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP}"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"

Name "${APP}"
OutFile "..\publish\ShowMeHow-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP}"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true

VIProductVersion "${VERSION}.0"
VIFileVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "FileDescription" "${APP} installer"
VIAddVersionKey "LegalCopyright" "MIT License"

!define MUI_ICON "..\assets\ShowMeHow.ico"
!define MUI_UNICON "..\assets\ShowMeHow.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\ShowMeHow.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start ShowMeHow (press Ctrl+Alt+R to record)"
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Windows locks a running program, so ask the person to exit it instead of killing it mid-recording.
!macro RemoveOldExe UN
Function ${UN}RemoveOldExe
  retry:
  ClearErrors
  Delete "$INSTDIR\ShowMeHow.exe"
  ${If} ${Errors}
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "ShowMeHow is running.$\r$\n$\r$\nRight-click its icon near the clock, choose Exit, then press Retry." /SD IDCANCEL IDRETRY retry
    SetErrorLevel 2
    Quit
  ${EndIf}
FunctionEnd
!macroend
!insertmacro RemoveOldExe ""
!insertmacro RemoveOldExe "un."

Function .onInit
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_ICONSTOP "ShowMeHow needs .NET Framework 4.8. Install the latest Windows updates, then try again." /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
FunctionEnd

Section "ShowMeHow (required)" SecApp
  SectionIn RO
  Call RemoveOldExe
  SetOutPath "$INSTDIR"
  File "..\bin\Release\net48\ShowMeHow.exe"
  File "..\LICENSE"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\ShowMeHow.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\ShowMeHow.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "ShowMeHow open-source project"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" 500
  ; Tells Windows to redraw icons, so an update does not keep showing the old one.
  System::Call 'shell32::SHChangeNotify(i 0x8000000, i 0, p 0, p 0)'
SectionEnd

Section /o "Desktop shortcut" SecDesktop
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\ShowMeHow.exe"
SectionEnd

Section /o "Start with Windows" SecStartup
  WriteRegStr HKCU "${RUN_KEY}" "${APP}" '"$INSTDIR\ShowMeHow.exe" --quiet'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecApp} "The app and a Start menu entry."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Adds an icon to your desktop."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartup} "Starts ShowMeHow when you sign in, so the shortcut is always ready."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; Removes what the installer added, and the settings. Saved guides are kept.
Section "Uninstall"
  Call un.RemoveOldExe
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$APPDATA\${APP}\settings.json"
  RMDir "$APPDATA\${APP}"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegValue HKCU "${RUN_KEY}" "${APP}"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
