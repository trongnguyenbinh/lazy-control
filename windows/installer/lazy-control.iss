#define AppExe "LazyControl.exe"
#define AppVersion RemoveFileExt(GetVersionNumbersString(AddBackslash(SourcePath) + "..\publish\" + AppExe))
#define RunningMutex "Local\LazyControl.App"

[Setup]
AppId={{6E0B7C52-2B0E-4E55-9C0B-4C2F2C1D7A10}
AppName=Lazy Control
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\Lazy Control
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=Lazy-Control-Setup-{#AppVersion}
AppMutex={#RunningMutex}
SetupIconFile=..\src\LazyControl.App\logo.ico
UninstallDisplayIcon={app}\{#AppExe}
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Messages]
SetupAppRunningError=%1 is running.%n%nRight-click its icon next to the clock and choose Exit, then click OK to continue, or Cancel to stop the installation.
ConfirmUninstall=Remove %1 from this PC?%n%nIf it is running, it will be closed. "Start with Windows" and the chosen language are removed.%n%nYour saved devices and paired PCs stay in %%LOCALAPPDATA%%\LazyControl, so they are there if you install %1 again. Delete that folder to remove them.
UninstallAppRunningError=%1 could not be closed.%n%nRight-click its icon next to the clock and choose Exit, then click OK to continue, or Cancel to keep %1.

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "..\..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\..\NOTICE"; DestDir: "{app}"; DestName: "NOTICE.txt"; Flags: ignoreversion
Source: "licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Lazy Control"; Filename: "{app}\{#AppExe}"

[Run]
Filename: "{app}\{#AppExe}"; Flags: nowait postinstall skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "LazyControl"; Flags: dontcreatekey uninsdeletevalue
Root: HKCU; Subkey: "Software\LazyControl"; Flags: dontcreatekey uninsdeletekey

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\LazyControl\WebView2"
Type: files; Name: "{usersendto}\Lazy Control.lnk"

[Code]
const
  StopChecks = 50;
  StopCheckMs = 100;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode, Check: Integer;
begin
  if (CurUninstallStep <> usAppMutexCheck) or not CheckForMutexes('{#RunningMutex}') then
    Exit;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  for Check := 1 to StopChecks do
  begin
    if not CheckForMutexes('{#RunningMutex}') then
      Break;
    Sleep(StopCheckMs);
  end;
end;
