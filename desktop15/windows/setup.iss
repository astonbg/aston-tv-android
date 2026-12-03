; Aston TV 15 — инсталатор за Windows 11
#define V "15.0.2"
[Setup]
AppId={{6E7D2C3A-5B1F-4C8E-9A0D-A5704E715015}
AppName=Aston TV
AppVersion={#V}
CloseApplications=force
RestartApplications=no
AppPublisher=Aston TV
DefaultDirName={autopf}\Aston TV
DefaultGroupName=Aston TV
DisableProgramGroupPage=yes
OutputDir=..\..\dist
OutputBaseFilename=AstonTV-Windows-Setup-{#V}
SetupIconFile=AstonTV.ico
UninstallDisplayIcon={app}\AstonTV.exe
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequiredOverridesAllowed=dialog
WizardStyle=modern
[Languages]
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"
[Tasks]
Name: "desktopicon"; Description: "Икона на работния плот"; GroupDescription: "Допълнително:"
[Files]
Source: "publish\AstonTV.exe"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\Aston TV"; Filename: "{app}\AstonTV.exe"
Name: "{autodesktop}\Aston TV"; Filename: "{app}\AstonTV.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\AstonTV.exe"; Description: "Пусни Aston TV"; Flags: nowait postinstall
