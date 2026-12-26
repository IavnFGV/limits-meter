; Built by package.ps1. Installs for the current user, without administrator rights. .NET is inside.
[Setup]
AppId={{B4C5A0D7-52A4-4B7E-8B5D-1B7D0F1C6E92}
AppName=Limits Meter
AppVersion={#Version}
AppVerName=Limits Meter {#Version}
AppPublisher=IavnFGV
VersionInfoDescription=Limits Meter {#Version}
DefaultDirName={localappdata}\Programs\LimitsMeter
DisableDirPage=no
DisableProgramGroupPage=yes
DefaultGroupName=Limits Meter
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=LimitsMeter-{#Version}-win-x64-setup
#ifdef Trial
Compression=lzma2/fast
#else
Compression=lzma2/max
#endif
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\LimitsMeter.App\app.ico
UninstallDisplayIcon={app}\app\LimitsMeter.exe
UninstallDisplayName=Limits Meter
SetupLogging=yes
; Windows' own "close the applications" would also offer to close an editor or a browser.
CloseApplications=no
RestartApplications=no

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
; Asked once. Later it is changed in the settings of the program, and an update must not undo that.
Name: "autostart"; Description: "Запускать виджет вместе с Windows"; Check: FirstTime

[InstallDelete]
; Files that the new version no longer has, such as the key for feedback, must not stay.
Type: filesandordirs; Name: "{app}\app"

[Files]
Source: "processes.ps1"; Flags: dontcopy
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Limits Meter"; Filename: "{app}\app\LimitsMeter.exe"
Name: "{group}\Limits Meter, показ на выдуманных данных"; Filename: "{app}\app\LimitsMeter.exe"; Parameters: "--demo"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LimitsMeter"; ValueData: """{app}\app\LimitsMeter.exe"""; Tasks: autostart

[Run]
Filename: "{app}\app\LimitsMeter.exe"; Description: "Показать виджет"; Flags: postinstall nowait skipifsilent
Filename: "{app}\app\LimitsMeter.exe"; Parameters: "{code:RelaunchArguments}"; Flags: nowait runascurrentuser; Check: Relaunch

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function FirstTime: Boolean;
begin
  Result := not RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B4C5A0D7-52A4-4B7E-8B5D-1B7D0F1C6E92}_is1');
end;

function Relaunch: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:RELAUNCH|0}') = '1');
end;

function RelaunchArguments(Param: String): String;
begin
  Result := '--updated';
  if ExpandConstant('{param:DEMO|0}') = '1' then Result := Result + ' --demo';
end;

{ ---------------------------------------------------------------- a running widget }
function Processes(Script, Arguments: String; var Code: Integer): Boolean;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + Script + '" -Root "' + ExpandConstant('{app}') +
    '" -Snapshot "' + ExpandConstant('{tmp}\running.txt') + '"' + Arguments, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

{ Empty when nothing from the folder is running any more, otherwise the reason to stop. }
function Free(Script: String; Silent: Boolean): String;
var
  Code: Integer;
  Names: AnsiString;
begin
  Result := '';
  if not DirExists(ExpandConstant('{app}')) then exit;
  Result := 'Не удалось проверить, запущен ли виджет. Закройте его и повторите.';
  if not Processes(Script, '', Code) then exit;
  if Code = 0 then begin
    Result := '';
    exit;
  end;
  if Code <> 64 then exit;
  Result := 'Виджет ещё работает. Закройте его и повторите. Файлы не изменены.';
  LoadStringFromFile(ExpandConstant('{tmp}\running.txt.names'), Names);
  Log('Running: ' + String(Names));
  if Silent then exit; { Nobody was asked, so nothing may be stopped. }
  if MsgBox('Сейчас работает:' + #13#10#13#10 + String(Names) + #13#10 + 'Закрыть и продолжить?',
    mbConfirmation, MB_YESNO or MB_DEFBUTTON2) <> IDYES then exit;
  if Processes(Script, ' -Stop', Code) and (Code = 0) then Result := '';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if DirExists(ExpandConstant('{app}\.git')) then begin
    Result := 'В этой папке лежит исходный код. Выберите другую.';
    exit;
  end;
  { The new script, also when an older version is being replaced. }
  ExtractTemporaryFile('processes.ps1');
  Result := Free(ExpandConstant('{tmp}\processes.ps1'), WizardSilent);
end;

function InitializeUninstall(): Boolean;
var
  Reason: String;
begin
  Reason := Free(ExpandConstant('{app}\installer\processes.ps1'), UninstallSilent);
  Result := Reason = '';
  if not Result and not UninstallSilent then MsgBox(Reason, mbError, MB_OK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
begin
  if Step <> usUninstall then exit;
  { Another copy of the program may have its own line there. }
  if RegQueryStringValue(HKCU, RunKey, 'LimitsMeter', Command) and
    (CompareText(Command, '"' + ExpandConstant('{app}\app\LimitsMeter.exe') + '"') = 0) then
    RegDeleteValue(HKCU, RunKey, 'LimitsMeter');
end;

#include "progress.iss"
