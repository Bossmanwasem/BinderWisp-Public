[Setup]
AppId=BinderWisp.Public
AppName=BinderWisp Public
AppVersion={#GetFileVersion("BinderWispPublic.exe")}
AppPublisher=BinderWisp
DefaultDirName={localappdata}\Programs\BinderWisp Public
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupIconFile=Source\BinderWisp.ico
UninstallDisplayIcon={app}\BinderWispPublic.exe
OutputDir=dist
OutputBaseFilename=BinderWispSetup
Compression=lzma2
DisableProgramGroupPage=yes
CloseApplications=yes
[Files]
Source: "BinderWispPublic.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Source\Keyrune-License.md"; DestDir: "{app}"
Source: "Source\Recognition\*"; DestDir: "{app}\Recognition"; Flags: ignoreversion
[Icons]
Name: "{userprograms}\BinderWisp Public"; Filename: "{app}\BinderWispPublic.exe"
[Run]
Filename: "{app}\BinderWispPublic.exe"; Description: "Open BinderWisp"; Flags: nowait postinstall skipifsilent
