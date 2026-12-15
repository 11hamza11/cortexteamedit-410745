[Setup]
AppName=Cortex Team Editor— V304
AppVersion=1.0.0
AppPublisher=@CortX_Team
DefaultDirName={localappdata}\Programs\cortexteamedit
DefaultGroupName=Cortex Team Editor— V304
PrivilegesRequired=lowest
OutputDir=installer_out
OutputBaseFilename=app
SetupIconFile=app.ico
UninstallDisplayIcon={app}\cortexteamedit.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "win_out\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Cortex Team Editor— V304"; Filename: "{app}\cortexteamedit.exe"
Name: "{autodesktop}\Cortex Team Editor— V304"; Filename: "{app}\cortexteamedit.exe"

[Run]
Filename: "{app}\cortexteamedit.exe"; Description: "Launch Cortex Team Editor— V304"; Flags: nowait postinstall skipifsilent
