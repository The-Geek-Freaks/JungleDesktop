#define AppName "JungleDesktop"
#define AppVersion "1.0"
[Setup]
AppId={{39A8B1CA-05B7-4F07-9558-267B3150C1C1}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=The Geek Freaks
AppPublisherURL=https://github.com/The-Geek-Freaks/JungleDesktop
AppSupportURL=https://github.com/The-Geek-Freaks/JungleDesktop/issues
AppUpdatesURL=https://github.com/The-Geek-Freaks/JungleDesktop/releases
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultDirName={localappdata}\Programs\JungleDesktop
DefaultGroupName=JungleDesktop
PrivilegesRequired=lowest
OutputDir=..\..\dist
OutputBaseFilename=JungleDesktop-1.0-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\JungleDesktop.exe
CloseApplications=no
RestartApplications=no
[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked
Name: autostart; Description: "Start JungleDesktop when I sign in (an existing shortcut is preserved)"; Flags: unchecked
[Files]
Source: "..\..\JungleDesktop.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Setup-Wizard.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Get-Dependencies.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Install-Monitor.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Driver-Lifecycle.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Configure-Monitor.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Enable-Autostart.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Disable-Autostart.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Setup-Monitor.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\Remove-Monitor.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\vdd_settings.xml"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\driver\LICENSE-*.txt"; DestDir: "{app}\driver"; Flags: ignoreversion
Source: "..\..\driver\provenance.json"; DestDir: "{app}\driver"; Flags: ignoreversion
Source: "..\..\docs\*"; DestDir: "{app}\docs"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\assets\*.png"; DestDir: "{app}\assets"; Flags: ignoreversion
[Icons]
Name: "{group}\JungleDesktop"; Filename: "{app}\JungleDesktop.exe"; WorkingDir: "{app}"
Name: "{group}\Setup wizard"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Setup-Wizard.ps1"""; WorkingDir: "{app}"
Name: "{group}\Uninstall JungleDesktop"; Filename: "{uninstallexe}"
Name: "{autodesktop}\JungleDesktop"; Filename: "{app}\JungleDesktop.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userstartup}\JungleDesktop"; Filename: "{app}\JungleDesktop.exe"; Parameters: "--autostart --tray"; WorkingDir: "{app}"; Tasks: autostart; Check: ShouldCreateStartupShortcut
[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Setup-Wizard.ps1"""; Description: "Open the setup wizard to check and configure prerequisites"; Flags: postinstall nowait skipifsilent

[Code]
function ShouldCreateStartupShortcut: Boolean;
var ShortcutPath: String;
begin
  ShortcutPath := ExpandConstant('{userstartup}\JungleDesktop.lnk');
  Result := not FileExists(ShortcutPath);
  if not Result then Log('Existing startup shortcut preserved: ' + ShortcutPath);
end;
