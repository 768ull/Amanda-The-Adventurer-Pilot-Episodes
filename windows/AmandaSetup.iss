#define AppName "Amanda - Pilot Episodes"
#define AppVersion "1.4.2"

[Setup]
AppId={{7C24C9F1-7A20-4AB9-9A43-2A54B44C1E62}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=768ull
DefaultDirName={localappdata}\Programs\Amanda Pilot Episodes
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\output
OutputBaseFilename=Amanda-Windows-Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\AmandaLauncher.exe
SetupLogging=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos:"; Flags: checkedonce

[Files]
Source: "..\payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "launcher\publish\AmandaLauncher.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\AmandaLauncher.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\AmandaLauncher.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AmandaLauncher.exe"; Description: "Abrir o menu dos jogos"; Flags: postinstall nowait skipifsilent
