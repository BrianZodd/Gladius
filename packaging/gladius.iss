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
Name: "hotkey"; Description: "Open Gladius with &Alt+W (a small helper starts with Windows)"; GroupDescription: "Hotkey:"
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\dist\gladius\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Gladius"; Filename: "{app}\gladius.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Gladius"; Filename: "{app}\gladius.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\gladius.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\gladius.exe"; Flags: uninsdeletekey

[Run]
; "default" keeps a hotkey the user already chose, including "off".
Filename: "{app}\gladius.exe"; Parameters: "--hotkey default"; Tasks: hotkey
; Setup stopped the helper, so bring back one that was turned on inside Gladius.
Filename: "{app}\gladius.exe"; Parameters: "--background"; Flags: nowait; Tasks: not hotkey
Filename: "{app}\gladius.exe"; Description: "Launch Gladius"; Flags: nowait postinstall skipifsilent unchecked

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ The helper keeps gladius.exe open, so it has to exit before files change. }
procedure StopHelper;
var
  ResultCode: Integer;
begin
  if FileExists(ExpandConstant('{app}\gladius.exe')) then
    Exec(ExpandConstant('{app}\gladius.exe'), '--stop-background', '', SW_HIDE,
      ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopHelper;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  StopHelper;
  { Leave the entry alone if it belongs to a copy running from source. }
  if RegQueryStringValue(HKEY_CURRENT_USER, RunKey, 'Gladius', Command) and
     (Pos(Lowercase(ExpandConstant('{app}\gladius.exe')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'Gladius');
end;
