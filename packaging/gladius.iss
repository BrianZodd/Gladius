#ifndef AppVersion
  #error AppVersion must be supplied by packaging/build.py
#endif

[Setup]
AppId={{9A6F18F6-1F58-4D50-933D-563A74A7D78B}
AppName=Gladius
AppVersion={#AppVersion}
AppPublisher=Brian Gomez
AppPublisherURL=https://github.com/BrianZodd/Gladius
AppSupportURL=https://github.com/BrianZodd/Gladius/issues
AppUpdatesURL=https://github.com/BrianZodd/Gladius/releases/latest
DefaultDirName={localappdata}\Programs\Gladius
DefaultGroupName=Gladius
DisableProgramGroupPage=yes
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
LicenseFile=..\LICENSE
InfoBeforeFile=THIRD-PARTY-NOTICES.txt
SetupIconFile=gladius.ico
UninstallDisplayIcon={app}\gladius.exe
UninstallDisplayName=Gladius
OutputDir=..\dist
OutputBaseFilename=Gladius-{#AppVersion}-Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
UsePreviousTasks=yes

[Tasks]
Name: "startup"; Description: "Start Gladius automatically when Windows starts (minimized to system tray)"; GroupDescription: "Startup:"
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\dist\gladius\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Gladius"; Filename: "{app}\gladius.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Gladius"; Filename: "{app}\gladius.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\gladius.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\gladius.exe"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Gladius"; ValueData: """{app}\gladius.exe"" --minimized"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\gladius.exe"; Description: "Launch Gladius"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ Stop any running Gladius instance (v1 helper or v2 tray app) before updating files. }
procedure StopRunningApp;
var
  ResultCode: Integer;
begin
  Exec('taskkill.exe', '/F /IM gladius.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  StopRunningApp;
  if RegQueryStringValue(HKEY_CURRENT_USER, RunKey, 'Gladius', Command) and
     (Pos(Lowercase(ExpandConstant('{app}\gladius.exe')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'Gladius');
end;
