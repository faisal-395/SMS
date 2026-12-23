; SchoolMS installer (Inno Setup 6.3+).
;
; Build:  pwsh build/publish.ps1          (release + obfuscation into publish\win-x64)
;         ISCC installer\setup.iss        (or ISCC /DAppVersion=1.2.0 installer\setup.iss)
; Needs:  installer\redist\postgresql-16-windows-x64.exe  (see redist\README.md)
;
; What it does
;   Fresh install: app -> C:\Program Files\SchoolMS, data -> C:\ProgramData\SchoolMS (uploads, backups, logs, licence);
;     installs PostgreSQL silently (or uses an existing one), creates the database and a login with a random password,
;     runs migrations, registers + starts the "SchoolMS" Windows service, opens TCP 5080 in the firewall for
;     other PCs on the LAN, and adds a desktop shortcut to http://localhost:5080.
;   Upgrade: stops the service, backs up the database (SchoolMS.Web.exe --backup), replaces the program files,
;     runs migrations and starts the service again. Settings, data and licence are kept.
;   Uninstall: removes the service, firewall rule and program files. School data is kept unless the person
;     explicitly ticks the option to remove it.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppName "SchoolMS"
#define ServiceName "SchoolMS"
#define AppPort "5080"
#define PublishDir "..\publish\win-x64"
#define PgInstallerName "postgresql-16-windows-x64.exe"
; Optional, from the licence generator's "Build installer" tab:
;   /DLicenseFile=<path to .lic>   the school's licence goes in, so SchoolMS is activated from the first start
;   /DOutputSuffix=-iqra-school    appended to the setup file name
;   /DSchoolName=Iqra School       shown on the installer's welcome page
#ifndef OutputSuffix
  #define OutputSuffix ""
#endif

; The installer must work on a PC with no internet, so everything it needs is packed inside it.
; Stop the build early, with a clear message, if a piece is missing.
#if !FileExists(AddBackslash(SourcePath) + PublishDir + "\SchoolMS.Web.exe")
  #error The release build is missing (publish\win-x64\SchoolMS.Web.exe). Run build\publish.ps1 first, or use build\build-installers.ps1.
#endif
#ifdef LicenseFile
  #if !FileExists(LicenseFile)
    #error The licence file given with /DLicenseFile was not found.
  #endif
#endif
#if !FileExists(AddBackslash(SourcePath) + "redist\" + PgInstallerName)
  #error installer\redist\postgresql-16-windows-x64.exe is missing. Download the PostgreSQL 16 Windows x86-64 installer once (see installer\redist\README.md) so schools can install without internet.
#endif

[Setup]
AppId={{6E3B1F2A-8C4D-4E59-9A7B-2F1C5D8E9A10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=SchoolMS
DefaultDirName={autopf}\SchoolMS
DisableDirPage=yes
DefaultGroupName=SchoolMS
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\publish
OutputBaseFilename=SchoolMS-Setup-{#AppVersion}{#OutputSuffix}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\SchoolMS.Web.exe
CloseApplications=no
SetupLogging=yes

[Dirs]
Name: "{commonappdata}\SchoolMS"; Flags: uninsneveruninstall
Name: "{commonappdata}\SchoolMS\data"; Flags: uninsneveruninstall
Name: "{commonappdata}\SchoolMS\backups"; Flags: uninsneveruninstall
Name: "{commonappdata}\SchoolMS\logs"; Flags: uninsneveruninstall

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,appsettings.Development.json"
Source: "scripts\setup-database.ps1"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "redist\{#PgInstallerName}"; DestDir: "{tmp}"; Flags: deleteafterinstall nocompression; Check: NeedsPostgres
#ifdef LicenseFile
; The school's licence: SchoolMS starts activated (a newer one replaces the old on upgrade). Without it: 15-day trial.
Source: "{#LicenseFile}"; DestDir: "{commonappdata}\SchoolMS\data"; DestName: "license.lic"; Flags: ignoreversion uninsneveruninstall
#endif

#ifdef SchoolName
[Messages]
WelcomeLabel2=This will install SchoolMS {#AppVersion} for {#SchoolName}.%n%nIt includes everything it needs (database included), so no internet connection is required.
#endif

[INI]
Filename: "{app}\SchoolMS.url"; Section: "InternetShortcut"; Key: "URL"; String: "http://localhost:{#AppPort}"

[Icons]
Name: "{autodesktop}\SchoolMS"; Filename: "{app}\SchoolMS.url"; IconFilename: "{app}\SchoolMS.Web.exe"
Name: "{group}\SchoolMS"; Filename: "{app}\SchoolMS.url"; IconFilename: "{app}\SchoolMS.Web.exe"

[UninstallDelete]
Type: files; Name: "{app}\SchoolMS.url"

[Run]
Filename: "http://localhost:{#AppPort}"; Description: "Open SchoolMS now"; Flags: postinstall shellexec nowait skipifsilent; Check: InstalledOk

[Code]
var
  PgPasswordPage: TInputQueryWizardPage;
  IsUpgrade: Boolean;
  SetupError: String;

function DataDir(): String;
begin
  Result := ExpandConstant('{commonappdata}\SchoolMS');
end;

function ConfigFile(): String;
begin
  Result := DataDir() + '\config\appsettings.Local.json';
end;

{ PostgreSQL registers itself under this key; no key means we install it. }
function PostgresInstalled(): Boolean;
var
  Names: TArrayOfString;
begin
  Result := RegGetSubkeyNames(HKLM64, 'SOFTWARE\PostgreSQL\Installations', Names) and (GetArrayLength(Names) > 0);
end;

function NeedsPostgres(): Boolean;
begin
  Result := (not IsUpgrade) and (not PostgresInstalled());
end;

function ServiceExists(): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\sc.exe'), 'query {#ServiceName}', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

{ Logs the command (never pass secrets on the command line: they would end up in the setup log). }
function RunHidden(const FileName, Params, WorkDir: String; var Code: Integer): Boolean;
begin
  Log('Running: ' + FileName + ' ' + Params);
  Result := Exec(FileName, Params, WorkDir, SW_HIDE, ewWaitUntilTerminated, Code);
  Log('Exit code: ' + IntToStr(Code));
end;

procedure StopService();
var
  Code, I: Integer;
begin
  if not ServiceExists() then Exit;
  RunHidden(ExpandConstant('{sys}\sc.exe'), 'stop {#ServiceName}', '', Code);
  { Wait up to 30 s for the service to stop. }
  for I := 1 to 30 do
  begin
    if Exec(ExpandConstant('{sys}\cmd.exe'), '/C sc query {#ServiceName} | find "STOPPED"', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then Exit;
    Sleep(1000);
  end;
end;

procedure InitializeWizard();
begin
  IsUpgrade := FileExists(ConfigFile());
  PgPasswordPage := CreateInputQueryPage(wpReady,
    'Existing PostgreSQL', 'PostgreSQL is already installed on this computer.',
    'SchoolMS will create its own database and login in it. Please enter the password of the "postgres" user. ' +
    'It is used once and not stored.');
  PgPasswordPage.Add('postgres password:', True);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = PgPasswordPage.ID) and (IsUpgrade or not PostgresInstalled());
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = PgPasswordPage.ID) and (Trim(PgPasswordPage.Values[0]) = '') then
  begin
    MsgBox('Please enter the postgres password.', mbError, MB_OK);
    Result := False;
  end;
end;

{ Upgrade: stop the service and back up the database with the OLD program before any file is replaced. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  OldExe: String;
begin
  Result := '';
  if not IsUpgrade then Exit;
  StopService();
  OldExe := ExpandConstant('{app}\SchoolMS.Web.exe');
  if FileExists(OldExe) then
  begin
    WizardForm.PreparingLabel.Caption := 'Backing up the database before upgrading...';
    if not RunHidden(OldExe, '--backup', ExpandConstant('{app}'), Code) or (Code <> 0) then
      Result := 'The database backup before the upgrade failed, so nothing was changed. ' +
                'See ' + DataDir() + '\logs for details, then run the installer again.';
  end;
end;

procedure Fail(const Msg: String);
begin
  SetupError := Msg;
  Log('FAILED: ' + Msg);
  MsgBox(Msg + #13#10#13#10 + 'The program files are installed but SchoolMS is not running yet. ' +
         'Details are in ' + DataDir() + '\logs. Fix the problem and run the installer again.', mbCriticalError, MB_OK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
  Params, Exe: String;
begin
  if CurStep <> ssPostInstall then Exit;
  Exe := ExpandConstant('{app}\SchoolMS.Web.exe');

  { 1. PostgreSQL, database, login and settings (fresh install only; the script does nothing on upgrade). }
  WizardForm.StatusLabel.Caption := 'Setting up the database (this can take a few minutes)...';
  Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{tmp}\setup-database.ps1') + '"' +
            ' -DataDir "' + DataDir() + '" -AppPort {#AppPort}';
  if NeedsPostgres() then
    Params := Params + ' -PgInstaller "' + ExpandConstant('{tmp}\{#PgInstallerName}') + '"'
  else if not IsUpgrade then
  begin
    { The password goes through a temp file (deleted by the script), not the command line or the log. }
    SaveStringToFile(ExpandConstant('{tmp}\pg.txt'), PgPasswordPage.Values[0], False);
    Params := Params + ' -SuperPasswordFile "' + ExpandConstant('{tmp}\pg.txt') + '"';
  end;
  if not RunHidden('powershell.exe', Params, ExpandConstant('{tmp}'), Code) or (Code <> 0) then
  begin
    DeleteFile(ExpandConstant('{tmp}\pg.txt'));
    Fail('Setting up the database failed.');
    Exit;
  end;

  { 2. Migrations. }
  WizardForm.StatusLabel.Caption := 'Updating the database...';
  if not RunHidden(Exe, '--migrate', ExpandConstant('{app}'), Code) or (Code <> 0) then
  begin
    Fail('Updating the database failed.');
    Exit;
  end;

  { 3. Windows service: starts with Windows, restarts itself if it stops unexpectedly. }
  WizardForm.StatusLabel.Caption := 'Starting the SchoolMS service...';
  if not ServiceExists() then
  begin
    if not RunHidden(ExpandConstant('{sys}\sc.exe'), 'create {#ServiceName} binPath= "\"' + Exe + '\"" start= delayed-auto DisplayName= "SchoolMS"', '', Code) or (Code <> 0) then
    begin
      Fail('Registering the SchoolMS service failed.');
      Exit;
    end;
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'description {#ServiceName} "SchoolMS school management (web app on port {#AppPort})"', '', Code);
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'failure {#ServiceName} reset= 86400 actions= restart/60000/restart/60000/restart/300000', '', Code);
  end;
  { 1056 = already running. }
  if not RunHidden(ExpandConstant('{sys}\sc.exe'), 'start {#ServiceName}', '', Code) or ((Code <> 0) and (Code <> 1056)) then
  begin
    Fail('Starting the SchoolMS service failed.');
    Exit;
  end;

  { 4. Firewall: other PCs on the school's network (private/domain profiles) can open the app. }
  RunHidden(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall delete rule name="SchoolMS"', '', Code);
  RunHidden(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall add rule name="SchoolMS" dir=in action=allow protocol=TCP localport={#AppPort} profile=private,domain', '', Code);
end;

function InstalledOk(): Boolean;
begin
  Result := SetupError = '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopService();
    Exec(ExpandConstant('{sys}\sc.exe'), 'delete {#ServiceName}', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall delete rule name="SchoolMS"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    { School data is kept unless the person explicitly asks to remove it (default: No). }
    if (not UninstallSilent()) and
       (MsgBox('SchoolMS has been removed. Your school data (backups, uploaded photos, logs and the licence) is still in ' +
               DataDir() + ', and the database is still in PostgreSQL.' + #13#10#13#10 +
               'Do you ALSO want to permanently delete the data folder? This cannot be undone.',
               mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(DataDir(), True, True, True);
  end;
end;
