; Build after running scripts\Publish-Windows.ps1.
; Requires Inno Setup 6 (ISCC.exe).
#define AppVersion "0.1.0"
#define PublishRoot "..\artifacts\windows"

[Setup]
AppId={{B1A2FBD0-3B93-4D0A-9E9B-4A4E2D32B6A1}
AppName=Context Board
AppVersion={#AppVersion}
DefaultDirName={autopf}\Context Board
DefaultGroupName=Context Board
OutputDir=..\artifacts\installer
OutputBaseFilename=ContextBoard-{#AppVersion}-win-x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
DisableProgramGroupPage=yes

[Files]
Source: "{#PublishRoot}\desktop\*"; DestDir: "{app}\desktop"; Flags: recursesubdirs ignoreversion
Source: "{#PublishRoot}\server\*"; DestDir: "{app}\server"; Flags: recursesubdirs ignoreversion
Source: "{#PublishRoot}\README.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Context Board"; Filename: "{app}\desktop\ContextBoard.Desktop.exe"
Name: "{group}\Context Board MCP server"; Filename: "{app}\server\TicketsWithAISystems.exe"

[UninstallDelete]
; Deliberately do not delete %LOCALAPPDATA%\ContextBoard or Board__DataDirectory data.
Type: filesandordirs; Name: "{app}"
