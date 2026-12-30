#ifndef Payload
  #error Run installer\Build.ps1 to prepare both Release payloads.
#endif
#ifdef InstallerTest
  #define Product "CodecGuard Setup Test"
  #define ProductId "Raudwin.CodecGuard.SetupTest"
  #define Prefix "TestOnly-"
#else
  #define Product "CodecGuard"
  #define ProductId "Raudwin.CodecGuard"
  #define Prefix ""
#endif

[Setup]
AppId={#ProductId}
AppName={#Product}
AppPublisher=Raudwin
AppVersion={#AppVersion}
VersionInfoVersion={#NumericVersion}.0
VersionInfoCompany=Raudwin
VersionInfoDescription={#Product} Setup
OutputBaseFilename={#Prefix}CodecGuard-{#AppVersion}-win-x64
SetupIconFile=..\src\CodecGuard.Tray\CodecGuard.ico
UninstallDisplayIcon={app}\CodecGuard.Tray.exe
WizardStyle=modern dynamic
DisableWelcomePage=no
PrivilegesRequired=admin
SetupArchitecture=x64
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
DefaultDirName={commonpf64}\{#Product}
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
UsePreviousTasks=no
; Account.iss verifies the interactive session before any per-user changes.
UsedUserAreasWarning=no
AllowNoIcons=no
AppMutex=Local\{#Product}
SetupMutex=Global\{#ProductId}.Installer
CloseApplications=no
RestartApplications=no
Compression=lzma2
SolidCompression=yes

[Messages]
#ifdef ExperimentalCodecs
WelcomeLabel2=Experimental codec build [name/ver]%n%nThis replaces the regular CodecGuard installation. It uses separate device profiles. Extra codecs have no hardware validation. Windows chooses the codec and a reconnect can interrupt playback.%n%nExit CodecGuard before installing. Reinstall the regular beta to return to its saved profiles.
#else
WelcomeLabel2=This will install [name/ver] on your computer.%n%nSetup registers a helper that reads Bluetooth codec events. Only the helper runs with administrator privileges. The tray runs under your normal account.%n%nExit {#Product} from the notification area before updating. Your device preferences will be preserved.
#endif

[Tasks]
Name: "startup"; Description: "Start {#Product} silently when I sign in"; GroupDescription: "Startup"; Check: StartupOwned
Name: "startup"; Description: "Start {#Product} silently when I sign in"; GroupDescription: "Startup"; Check: not StartupOwned; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts"; Check: DesktopOwned
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts"; Check: not DesktopOwned; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\Trace\*"; DestDir: "{app}\Trace"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#Product}"; Filename: "{app}\CodecGuard.Tray.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\{#Product}"; Filename: "{app}\CodecGuard.Tray.exe"; WorkingDir: "{app}"; Tasks: desktopicon; Check: DesktopAvailable

[InstallDelete]
Type: files; Name: "{userdesktop}\{#Product}.lnk"; Tasks: not desktopicon; Check: DesktopOwned

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#Product}"; ValueData: """{app}\CodecGuard.Tray.exe"" --tray"; Tasks: startup
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#Product}"; Flags: deletevalue; Tasks: not startup

#ifndef InstallerTest
[Run]
Filename: "{app}\CodecGuard.Tray.exe"; Description: "Open CodecGuard"; Flags: postinstall nowait skipifsilent runasoriginaluser
#endif

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  Product = '{#Product}';
  TaskName = '{#Product} Trace';
  RuntimeURL = 'https://dotnet.microsoft.com/en-us/download/dotnet/10.0';
  LogonInteractive = 3;
  RunHighest = 1;
  IgnoreNew = 2;
  FileAttributeReparsePoint = $400;

var
  Service, TaskRoot: Variant;
  Account, UserName, PreviousTask: String;
  CreatedTask, RegisteredTask, Installed, RemovePreferences: Boolean;

#include "Account.iss"

function FixedDir: String;
begin
  Result := ExpandConstant('{commonpf64}\{#Product}');
end;

function HelperPath: String;
begin
  Result := FixedDir + '\Trace\CodecGuard.Trace.exe';
end;

function StartupCommand: String;
begin
  Result := '"' + FixedDir + '\CodecGuard.Tray.exe" --tray';
end;

function HasRuntime(const Framework, RequiredFile: String): Boolean;
var
  Base, Path: String;
  F: TFindRec;
begin
  Result := False;
  if not RegQueryStringValue(HKLM32, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64', 'InstallLocation', Base) then
    Base := ExpandConstant('{commonpf64}\dotnet');
  Path := AddBackslash(Base) + 'shared\' + Framework + '\';
  if FindFirst(Path + '10.0.*', F) then
  try
    repeat
      if (StrToIntDef(Copy(F.Name, 6, 32), -1) >= 0) and
         FileExists(Path + F.Name + '\' + RequiredFile) then begin
        Result := True;
        Exit;
      end;
    until not FindNext(F);
  finally
    FindClose(F);
  end;
end;

function InitializeSetup: Boolean;
var
  Err: Integer;
begin
  Result := SameInteractiveAccount;
  if not Result then Exit;
  Result := HasRuntime('Microsoft.WindowsDesktop.App', 'System.Windows.Forms.dll') and
            HasRuntime('Microsoft.NETCore.App', 'coreclr.dll');
  if not Result then
    if SuppressibleMsgBox('Install the .NET 10 Desktop Runtime for Windows x64, then run Setup again.' + #13#10#13#10 +
       'Open the Microsoft download page?', mbError, MB_YESNO, IDNO) = IDYES then
      ShellExecAsOriginalUser('open', RuntimeURL, '', '', SW_SHOWNORMAL, ewNoWait, Err);
end;

function StartupOwned: Boolean;
var
  Command: String;
begin
  Result := RegQueryStringValue(HKCU, RunKey, Product, Command) and
            (CompareText(Command, StartupCommand) = 0);
end;

function DesktopOwned: Boolean;
var
  Path: String;
  Shell, Link: Variant;
begin
  Result := False;
  Path := ExpandConstant('{userdesktop}\{#Product}.lnk');
  if not FileExists(Path) or IsRedirected(Path) then Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Link := Shell.CreateShortcut(Path);
    Result := (CompareText(Link.TargetPath, FixedDir + '\CodecGuard.Tray.exe') = 0) and
              (Link.Arguments = '');
  except
    Log('Could not verify the desktop shortcut. Leaving it unchanged.');
  end;
end;

function DesktopAvailable: Boolean;
begin
  Result := not FileExists(ExpandConstant('{userdesktop}\{#Product}.lnk')) or DesktopOwned;
end;

procedure ConnectScheduler;
begin
  Service := CreateOleObject('Schedule.Service');
  Service.Connect;
  TaskRoot := Service.GetFolder('\');
  UserName := Service.ConnectedUser;
  Account := Service.ConnectedDomain + '\' + UserName;
end;

function FindTask(var Existing: Variant): Boolean;
var
  Entries, Item: Variant;
  I: Integer;
begin
  Entries := TaskRoot.GetTasks(1);
  Result := False;
  for I := 1 to Entries.Count do begin
    Item := Entries.Item(I);
    if CompareText(Item.Name, TaskName) = 0 then begin
      Existing := Item;
      Result := True;
      Exit;
    end;
  end;
end;

function OwnedTask(const Task: Variant): Boolean;
var
  Definition, Action: Variant;
  Principal: String;
begin
  Result := False;
  Definition := Task.Definition;
  if (Definition.Actions.Count <> 1) or (Definition.Triggers.Count <> 0) then Exit;
  Action := Definition.Actions.Item(1);
  Principal := Definition.Principal.UserId;
  Result := ((CompareText(Principal, Account) = 0) or (CompareText(Principal, UserName) = 0)) and
    (CompareText(Action.Path, HelperPath) = 0) and (Action.Arguments = '');
end;

procedure CopyWideBytes(Dest: AnsiString; Source: String; Size: DWORD_PTR);
  external 'RtlMoveMemory@kernel32.dll stdcall';

// Use the Windows scheduler CLI to register the XML generated by Schedule.Service.
procedure RegisterHelper(Xml: String; UpdateExisting: Boolean);
var
  TaskFile, Args: String;
  Data: AnsiString;
  Code: Integer;
begin
  TaskFile := ExpandConstant('{tmp}\helper.xml');
  // Preserve Task Scheduler's UTF-16 declaration, including non-ASCII account names.
  Xml := #$FEFF + Xml;
  SetLength(Data, Length(Xml) * 2);
  CopyWideBytes(Data, Xml, Length(Data));
  if not SaveStringToFile(TaskFile, Data, False) then
    RaiseException('Could not write the helper definition.');
  try
    Args := '/Create /TN "' + TaskName + '" /XML "' + TaskFile + '"';
    if UpdateExisting then Args := Args + ' /F';
    if not ExecAndLogOutput(ExpandConstant('{sys}\schtasks.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code, nil) or
       (Code <> 0) then
      RaiseException('Windows could not register the helper task. Error ' + IntToStr(Code));
  finally
    DeleteFile(TaskFile);
  end;
end;

procedure InstallHelper; forward;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Existing: Variant;
begin
  Result := '';
  if (CompareText(ExpandConstant('{app}'), FixedDir) <> 0) or
     IsRedirected(FixedDir) or IsRedirected(FixedDir + '\Trace') then begin
    Result := 'CodecGuard requires its fixed, unredirected Program Files directory.';
    Exit;
  end;
  if RegValueExists(HKCU, RunKey, Product) and not StartupOwned then begin
    Result := 'A different startup command already uses the name ' + Product + '.';
    Exit;
  end;
  try
    ConnectScheduler;
    if FindTask(Existing) then begin
      if not OwnedTask(Existing) then
        Result := 'The existing ' + TaskName + ' task belongs to another installation or account.'
      else if Existing.State = 4 then
        Result := 'Exit ' + Product + ' from the notification area and wait for its helper to stop.';
    end;
    if Result = '' then InstallHelper;
  except
    Result := 'Cannot configure Task Scheduler. ' + GetExceptionMessage;
  end;
end;

procedure InstallHelper;
var
  Def, Action, Existing, Registered: Variant;
begin
  Def := Service.NewTask(0);
  Def.RegistrationInfo.Description := 'Read Bluetooth codec events on demand for the CodecGuard tray.';
  Def.Principal.UserId := Account;
  Def.Principal.LogonType := LogonInteractive;
  Def.Principal.RunLevel := RunHighest;
  Def.Settings.Enabled := True;
  Def.Settings.AllowDemandStart := True;
  Def.Settings.DisallowStartIfOnBatteries := False;
  Def.Settings.StopIfGoingOnBatteries := False;
  Def.Settings.MultipleInstances := IgnoreNew;
  Def.Settings.ExecutionTimeLimit := 'PT0S';
  Action := Def.Actions.Create(0);
  Action.Path := HelperPath;
  Action.WorkingDirectory := ExtractFileDir(HelperPath);
  CreatedTask := not FindTask(Existing);
  if not CreatedTask then begin
    if not OwnedTask(Existing) then RaiseException('The helper task changed during setup.');
    PreviousTask := Existing.Xml;
  end;
  Log('Registering helper task');
  RegisterHelper(Def.XmlText, not CreatedTask);
  Log('Verifying helper task');
  RegisteredTask := True;
  if not FindTask(Registered) or not OwnedTask(Registered) or
     (Registered.Definition.Principal.LogonType <> LogonInteractive) or
     (Registered.Definition.Principal.RunLevel <> RunHighest) or
     (CompareText(Registered.Definition.Actions.Item(1).WorkingDirectory, ExtractFileDir(HelperPath)) <> 0) then
    RaiseException('Could not verify the registered helper task.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then Installed := True;
end;

procedure DeinitializeSetup;
var
  Existing: Variant;
begin
  if Installed or not RegisteredTask then Exit;
  if FindTask(Existing) and OwnedTask(Existing) then begin
    if CreatedTask then TaskRoot.DeleteTask(TaskName, 0)
    else RegisterHelper(PreviousTask, True);
  end;
end;

function InitializeUninstall: Boolean;
var
  Existing: Variant;
begin
  Result := False;
  if not SameInteractiveAccount then Exit;
  try
    ConnectScheduler;
    if FindTask(Existing) and (not OwnedTask(Existing) or (Existing.State = 4)) then begin
      SuppressibleMsgBox('The helper is still running or belongs to a different account. Exit the tray and check Task Scheduler.', mbError, MB_OK, IDOK);
      Exit;
    end;
    Result := True;
  except
    SuppressibleMsgBox(GetExceptionMessage, mbError, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Existing: Variant;
  DataDir: String;
begin
  if CurUninstallStep = usUninstall then begin
    RemovePreferences := SuppressibleMsgBox('Also remove your saved device profiles, settings and appearance?' + #13#10#13#10 +
      'Choose No to keep them for a future installation.', mbConfirmation,
      MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES;
    if FindTask(Existing) and OwnedTask(Existing) then TaskRoot.DeleteTask(TaskName, 0);
    if StartupOwned then RegDeleteValue(HKCU, RunKey, Product);
  end;
  if (CurUninstallStep = usPostUninstall) and RemovePreferences then begin
    DataDir := ExpandConstant('{localappdata}\{#Product}');
    if not DirExists(DataDir) or IsRedirected(DataDir) then Exit;
    DeleteFile(DataDir + '\profiles.json');
    DeleteFile(DataDir + '\profiles.experimental.json');
    DeleteFile(DataDir + '\settings.json');
    DeleteFile(DataDir + '\appearance.txt');
    DeleteFile(DataDir + '\quick-start.json');
    RemoveDir(DataDir);
  end;
end;
