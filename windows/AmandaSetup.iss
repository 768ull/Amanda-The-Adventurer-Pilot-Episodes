#ifndef AppVersion
  #define AppVersion "1.0"
#endif
#ifndef PayloadDir
  #error PayloadDir must be supplied to the compiler
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif

#define AppName "Amanda - Pilot Episodes " + AppVersion

[Setup]
AppId=Amanda-Pilot-Episodes-{#AppVersion}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=768ull
DefaultDirName={localappdata}\Programs\Amanda Pilot Episodes\{#AppVersion}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesInstallIn64BitMode=x64
OutputDir={#OutputDir}
OutputBaseFilename=Amanda-{#AppVersion}-Windows-Setup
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
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "launcher\publish\AmandaLauncher.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\AmandaLauncher.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\AmandaLauncher.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AmandaLauncher.exe"; Description: "Abrir o menu do jogo"; Flags: postinstall nowait skipifsilent
