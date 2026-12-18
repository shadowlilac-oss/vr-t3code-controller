#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif
#ifndef OutputBaseName
  #define OutputBaseName "VrT3CodeController-Setup-" + AppVersion + "-win-x64"
#endif

[Setup]
AppId={{7B6A2E5C-4D39-4B4A-9E63-2C1B9F4D1A82}
AppName=T3 Code VR Wrist Controller
AppVersion={#AppVersion}
AppVerName=T3 Code VR Wrist Controller {#AppVersion}
AppPublisher=vr-t3code-controller
DefaultDirName={autopf}\VrT3CodeController
DefaultGroupName=T3 Code VR Wrist Controller
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
UninstallDisplayIcon={app}\VrT3CodeController.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"
Name: "steamvrautolaunch"; Description: "Register auto-launch with SteamVR"; GroupDescription: "SteamVR integration:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\T3 Code VR Wrist Controller"; Filename: "{app}\VrT3CodeController.exe"
Name: "{autodesktop}\T3 Code VR Wrist Controller"; Filename: "{app}\VrT3CodeController.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\VrT3CodeController.exe"; Parameters: "--register-manifest"; Flags: runhidden skipifdoesntexist; Tasks: steamvrautolaunch
Filename: "{app}\VrT3CodeController.exe"; Description: "Launch T3 Code VR Wrist Controller"; Flags: nowait postinstall skipifsilent
