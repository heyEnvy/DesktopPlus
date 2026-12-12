; Build: dotnet publish src/DesktopPlus -c Release --self-contained -o publish-sc
;        ISCC installer/DesktopPlus.iss
#define AppVersion "1.0.2"

[Setup]
AppId={{B7C1F3A2-5D84-4E0B-9C6A-DE5470A1B501}
AppName=Desktop+
AppVersion={#AppVersion}
AppPublisher=heyEnvy
AppPublisherURL=https://github.com/heyEnvy/DesktopPlus
DefaultDirName={autopf}\DesktopPlus
DefaultGroupName=Desktop+
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=..\dist
OutputBaseFilename=DesktopPlus-Setup
SetupIconFile=..\src\DesktopPlus\Assets\app.ico
UninstallDisplayIcon={app}\DesktopPlus.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=force

[Files]
Source: "..\publish-sc\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Desktop+"; Filename: "{app}\DesktopPlus.exe"

[Run]
Filename: "{app}\DesktopPlus.exe"; Description: "Launch Desktop+"; Flags: nowait postinstall skipifsilent
