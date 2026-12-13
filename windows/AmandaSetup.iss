#ifndef PayloadDir
  #error PayloadDir must be supplied
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif
#define AppName "Amanda The Adventure: Pilot Episode Collections"
#define ShortcutName "Amanda The Adventure Pilot Episode Collections"

[Setup]
AppId=Amanda-The-Adventure-Pilot-Episode-Collections
AppName={#AppName}
AppVersion=1.0.3
CloseApplications=force
CloseApplicationsFilter=Amanda The Adventurer.exe,AmandaLauncher.exe,UnityCrashHandler64.exe,UnityCrashHandler32.exe
RestartApplications=no
AppPublisher=768ull
DefaultDirName={autopf}\Amanda The Adventure Pilot Episode Collections
DefaultGroupName={#ShortcutName}
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64
OutputDir={#OutputDir}
OutputBaseFilename=Amanda-The-Adventure-Pilot-Episode-Collections-Setup
SetupIconFile=launcher\Assets\Amanda.ico
UninstallDisplayIcon={app}\AmandaLauncher.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
DisableProgramGroupPage=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos:"; Flags: checkedonce

[Files]
Source: "{#PayloadDir}\Games\*"; DestDir: "{app}\Games"; Flags: ignoreversion recursesubdirs createallsubdirs restartreplace
Source: "launcher\publish\AmandaLauncher.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "launcher\Assets\Amanda.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "launcher\Assets\Amanda.png"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "launcher\Assets\TV-Static.png"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "launcher\Assets\Menu-Music.wav"; DestDir: "{app}\Assets"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#ShortcutName}"; Filename: "{app}\AmandaLauncher.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ShortcutName}"; Filename: "{app}\AmandaLauncher.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AmandaLauncher.exe"; Description: "Abrir Pilot Episode Collections"; Flags: postinstall nowait skipifsilent