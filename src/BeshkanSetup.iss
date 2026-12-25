#define MyAppName "Beshkan"
#define MyAppVersion "0.3.1"
#define MyAppPublisher "arshiatxd"
#define MyAppCopyright "Copyright (C) arshiatxd"
#define MyAppExeName "Beshkan.exe"

[Setup]
AppId={{B48C9C3E-7E21-4E53-9A84-9B3C7E6A4F21}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppCopyright={#MyAppCopyright}
VersionInfoVersion=0.3.1.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoCopyright={#MyAppCopyright}
VersionInfoDescription={#MyAppName} Installer
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=.
OutputBaseFilename=BeshkanSetup
SetupIconFile=app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=Beshkan.exe,BeshkanEngine.exe,ciadpi.exe,xray.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "bin\Release\net10.0-windows\Beshkan.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Beshkan.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Beshkan.deps.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Beshkan.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\BeshkanEngine.exe"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\ciadpi.exe"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\xray.exe"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\discord-list.txt"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\drover-packet.bin"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\drover.ini"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\version.dll"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\WinDivert.dll"; DestDir: "{app}\Core"; Flags: ignoreversion
Source: "bin\Release\net10.0-windows\Core\WinDivert64.sys"; DestDir: "{app}\Core"; Flags: ignoreversion

[InstallDelete]
Type: files; Name: "{localappdata}\Beshkan\*.json"; Check: not WizardSilent
Type: files; Name: "{app}\Core\active-list.txt"

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Beshkan"
Type: files; Name: "{app}\Core\active-list.txt"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent shellexec
Filename: "{app}\{#MyAppExeName}"; Flags: nowait; Check: WizardSilent
