; Inno Setup Script for TATE Developer Activation Manager
; Produces a standalone Windows executable installer from the .NET 10 self-contained publish output.

#define MyAppName "TATE Developer Activation Manager"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "TATE"
#define MyAppExeName "TateDeveloperActivationManager.exe"
#define PublishDir "..\publish\win-x64"

[Setup]
AppId={{8D6F7D24-4D31-4287-B0F5-1C76B2A3099E}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\TATE\DeveloperActivationManager
DefaultGroupName=TATE Developer Tools
AllowNoIcons=yes
OutputDir=..\release-installer
OutputBaseFilename=TateDeveloperActivationManager-Setup-{#MyAppVersion}-win-x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
