; Inno Setup script for codex-tray — per-user install, no admin required.
; Built by .github/workflows/release.yml with:
;   ISCC.exe /DAppVersion=x.y.z /DPublishDir=<abs path to publish\win-x64> codex-tray.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish\win-x64"
#endif

[Setup]
AppId={{A8652AB7-365C-4F13-BC25-2F8B091937EA}
AppName=codex-tray
AppVersion={#AppVersion}
AppPublisher=awkto
AppPublisherURL=https://github.com/awkto/codex-tray
DefaultDirName={localappdata}\Programs\codex-tray
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=codex-tray-setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
UninstallDisplayIcon={app}\codex-tray.exe
WizardStyle=modern

[Tasks]
Name: "startup"; Description: "Start codex-tray when you sign in to Windows"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\codex-tray"; Filename: "{app}\codex-tray.exe"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; \
  ValueName: "codex-tray"; ValueData: """{app}\codex-tray.exe"""; Tasks: startup; \
  Flags: uninsdeletevalue

[Run]
Filename: "{app}\codex-tray.exe"; Description: "Launch codex-tray"; \
  Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /im codex-tray.exe /f"; \
  Flags: runhidden; RunOnceId: "KillTray"
