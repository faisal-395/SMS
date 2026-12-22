; SchoolMS License Generator installer (Inno Setup 6.3+). FOR THE VENDOR ONLY: never give this to a school.
;
; Build:  dotnet publish tools\SchoolMS.LicenseGen.Desktop -p:PublishProfile=win-x64   (into publish\licensegen)
;         ISCC installer\licensegen.iss
;   or simply: pwsh build\build-installers.ps1
;
; The app is one self-contained exe, so it installs and runs without internet and without .NET on the PC.
; Installs for the current Windows user only (no administrator rights needed). Uninstalling keeps the settings
; and the list of issued licences in %APPDATA%\SchoolMS License Generator, and never touches the private key.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppName "SchoolMS License Generator"
#define ExeName "SchoolMS License Generator.exe"
#define PublishDir "..\publish\licensegen"

#if !FileExists(AddBackslash(SourcePath) + PublishDir + "\" + ExeName)
  #error The licence generator is not built yet (publish\licensegen). Run: dotnet publish tools\SchoolMS.LicenseGen.Desktop -p:PublishProfile=win-x64
#endif

[Setup]
AppId={{B2F4D6C8-1A3E-4C5B-9D7F-0E2A4B6C8D1F}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=SchoolMS
DefaultDirName={localappdata}\Programs\SchoolMS License Generator
DisableDirPage=auto
DefaultGroupName=SchoolMS License Generator
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\publish
OutputBaseFilename=SchoolMS-LicenseGenerator-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#ExeName}

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#PublishDir}\{#ExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#ExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ExeName}"; Description: "Open {#AppName} now"; Flags: postinstall nowait skipifsilent
