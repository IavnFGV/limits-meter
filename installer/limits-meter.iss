; Built by package.ps1. Installs for the current user, without administrator rights.
; Rainmeter that is already there is used as is; otherwise the official one is downloaded into the chosen folder.
#define RainmeterUrl "https://github.com/rainmeter/rainmeter/releases/download/v5.0.0.5385/Rainmeter-5.0.exe"
#define RainmeterHash "2282294f775ee9c3f26ff9f4dc0ff155e795011c0b52569d6e1fa50ba52bd1ec"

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
; Without it a 32-bit PowerShell starts and cannot see the path of a 64-bit Rainmeter.
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=LimitsMeter-{#Version}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=Limits Meter
SetupLogging=yes
CloseApplications=no
RestartApplications=no

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "autostart"; Description: "Запускать виджет вместе с Windows"; Check: OwnEngine

[InstallDelete]
Type: filesandordirs; Name: "{app}\skin"

[Files]
Source: "engine.ps1"; Flags: dontcopy
Source: "{#Payload}\@Resources\SteamUsage.ps1"; Flags: dontcopy
Source: "engine.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\*"; DestDir: "{app}\skin"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Limits Meter"; Filename: "{app}\Rainmeter\Rainmeter.exe"; WorkingDir: "{app}\Rainmeter"; Check: OwnEngine
Name: "{group}\Версия и обновления"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File ""{app}\skin\@Resources\Updates.ps1"""; Flags: runminimized
Name: "{userstartup}\Limits Meter"; Filename: "{app}\Rainmeter\Rainmeter.exe"; WorkingDir: "{app}\Rainmeter"; Tasks: autostart; Check: OwnEngine

[UninstallDelete]
; Our own Rainmeter only. One that was installed before stays untouched.
Type: filesandordirs; Name: "{app}\Rainmeter"
Type: files; Name: "{app}\installed.txt"

[Code]
var
  Accounts: TWizardPage;
  Status: array[0..1] of TNewStaticText;
  Buttons: array[0..1] of TNewButton;
  State: array[0..1] of String;
  EngineKnown, EngineFound: Boolean;

function PowerShell(Script, Arguments: String; Show: Integer; var Code: Integer): Boolean;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass -File "' + Script + '" ' + Arguments, '', Show, ewWaitUntilTerminated, Code);
end;

function ReadText(Name: String): String;
var
  Lines: TArrayOfString;
begin
  Result := '';
  if LoadStringsFromFile(Name, Lines) and (GetArrayLength(Lines) > 0) then Result := Lines[0];
end;

{ Answers in Text; the result is the exit code of engine.ps1. }
function Engine(Script, Action, More: String; var Text: String): Integer;
var
  Answer: String;
begin
  Answer := ExpandConstant('{tmp}\engine.txt');
  DeleteFile(Answer);
  if not PowerShell(Script, '-Action ' + Action + ' -App "' + ExpandConstant('{app}') + '" -Result "' + Answer + '"' + More, SW_HIDE, Result) then
    Result := 1;
  Text := ReadText(Answer);
  Log('engine.ps1 ' + Action + ': ' + IntToStr(Result) + ' ' + Text);
end;

{ True when the widget will live in a Rainmeter of its own, inside the chosen folder. }
function OwnEngine: Boolean;
var
  Text: String;
begin
  if not EngineKnown then begin
    ExtractTemporaryFile('engine.ps1');
    EngineFound := (Engine(ExpandConstant('{tmp}\engine.ps1'), 'Find', '', Text) = 0) and
      (CompareText(Text, ExpandConstant('{app}\Rainmeter\Rainmeter.exe')) <> 0);
    EngineKnown := True;
  end;
  Result := not EngineFound;
end;

{ ---------------------------------------------------------------- page with Codex and Claude }
function Title(I: Integer): String;
begin
  if I = 0 then Result := 'Codex' else Result := 'Claude';
end;

procedure CheckAccounts;
var
  Lines: TArrayOfString;
  Answer, Line, Text: String;
  I, N, P, Code: Integer;
begin
  for I := 0 to 1 do begin
    Status[I].Caption := Title(I) + ': проверяю...';
    Buttons[I].Visible := False;
  end;
  WizardForm.Refresh;
  Answer := ExpandConstant('{tmp}\usage.txt');
  DeleteFile(Answer);
  ExtractTemporaryFile('SteamUsage.ps1');
  PowerShell(ExpandConstant('{tmp}\SteamUsage.ps1'), '-OutFile "' + Answer + '"', SW_HIDE, Code);
  if not LoadStringsFromFile(Answer, Lines) then SetArrayLength(Lines, 0);
  for I := 0 to 1 do begin
    State[I] := 'error';
    for N := 0 to GetArrayLength(Lines) - 1 do begin
      Line := Lines[N];
      if Pos(Lowercase(Title(I)) + #9, Line) <> 1 then continue;
      repeat
        P := Pos(#9, Line);
        if P > 0 then Delete(Line, 1, P);
      until P = 0;
      State[I] := Line;
    end;
    Text := 'не ответил. Виджет попробует ещё раз сам.';
    if State[I] = 'ok' then Text := 'всё готово, остатки читаются.';
    if State[I] = 'missing' then Text := 'программа не найдена. Без неё остатков не будет.';
    if State[I] = 'login' then Text := 'нужно войти в аккаунт.';
    if State[I] = 'old' then Text := 'эта версия не умеет показывать остатки, обновите её.';
    Status[I].Caption := Title(I) + ': ' + Text;
    Buttons[I].Visible := (State[I] = 'missing') or (State[I] = 'login');
    if State[I] = 'login' then Buttons[I].Caption := 'Войти' else Buttons[I].Caption := 'Как установить';
  end;
end;

procedure AccountClick(Sender: TObject);
var
  I, Code: Integer;
  Address: String;
begin
  I := TNewButton(Sender).Tag;
  if State[I] = 'login' then begin
    PowerShell(ExpandConstant('{tmp}\SteamUsage.ps1'), '-Login ' + Lowercase(Title(I)), SW_SHOWNORMAL, Code);
    CheckAccounts;
    exit;
  end;
  if I = 0 then Address := 'https://developers.openai.com/codex/cli' else Address := 'https://code.claude.com/docs/en/setup';
  ShellExec('open', Address, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure RecheckClick(Sender: TObject);
begin
  CheckAccounts;
end;

procedure InitializeWizard;
var
  I: Integer;
  Again: TNewButton;
begin
  Accounts := CreateCustomPage(wpSelectDir, 'Codex и Claude',
    'Виджет спрашивает остатки у программ codex и claude. Хватит и одной из них.');
  for I := 0 to 1 do begin
    Status[I] := TNewStaticText.Create(Accounts);
    Status[I].Parent := Accounts.Surface;
    Status[I].Top := ScaleY(8 + I * 64);
    Status[I].Width := Accounts.SurfaceWidth;
    Buttons[I] := TNewButton.Create(Accounts);
    Buttons[I].Parent := Accounts.Surface;
    Buttons[I].Top := ScaleY(28 + I * 64);
    Buttons[I].Width := ScaleX(120);
    Buttons[I].Height := ScaleY(25);
    Buttons[I].Tag := I;
    Buttons[I].Visible := False;
    Buttons[I].OnClick := @AccountClick;
  end;
  Again := TNewButton.Create(Accounts);
  Again.Parent := Accounts.Surface;
  Again.Top := ScaleY(148);
  Again.Width := ScaleX(140);
  Again.Height := ScaleY(25);
  Again.Caption := 'Проверить снова';
  Again.OnClick := @RecheckClick;
end;

procedure CurPageChanged(PageId: Integer);
begin
  if PageId = wpSelectDir then EngineKnown := False; { The answer depends on the folder. }
  if (PageId = Accounts.ID) and not WizardSilent and (State[0] = '') then CheckAccounts;
end;

{ ---------------------------------------------------------------- installing }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Script, Text: String;
  Code: Integer;
begin
  Result := '';
  if DirExists(ExpandConstant('{app}\.git')) then begin
    Result := 'В этой папке лежит исходный код. Выберите другую.';
    exit;
  end;
  ExtractTemporaryFile('engine.ps1');
  Script := ExpandConstant('{tmp}\engine.ps1');
  Code := Engine(Script, 'Find', '', Text);
  if Code = 3 then begin
    Result := 'Работает неподходящий Rainmeter: старый или запущенный из временной папки. Закройте его и повторите.' + #13#10 + Text;
    if WizardSilent then exit; { Nobody was asked, so nothing may be stopped. }
    if MsgBox('Сейчас работает Rainmeter, который не подходит: он старый или лежит во временной папке.' + #13#10#13#10 + Text + #13#10#13#10 +
      'Закрыть его и продолжить?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) <> IDYES then exit;
    if Engine(Script, 'Close', '', Text) <> 0 then begin
      Result := Text;
      exit;
    end;
    Result := '';
    Code := Engine(Script, 'Find', '', Text);
  end;
  if Code = 2 then
    try
      DownloadTemporaryFile('{#RainmeterUrl}', 'rainmeter-setup.exe', '{#RainmeterHash}', nil);
    except
      Result := 'Не удалось скачать Rainmeter. Проверьте интернет и повторите.' + #13#10 + GetExceptionMessage;
    end
  else if Code <> 0 then Result := 'Не удалось проверить Rainmeter. ' + Text;
end;

procedure CurStepChanged(Step: TSetupStep);
var
  Text: String;
begin
  if Step <> ssPostInstall then exit;
  WizardForm.StatusLabel.Caption := 'Запускаю виджет...';
  if Engine(ExpandConstant('{app}\engine.ps1'), 'Install', ' -Setup "' + ExpandConstant('{tmp}\rainmeter-setup.exe') + '"', Text) <> 0 then
    RaiseException('Не удалось добавить виджет в Rainmeter. ' + Text);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Text: String;
begin
  if Step <> usUninstall then exit;
  if Engine(ExpandConstant('{app}\engine.ps1'), 'Remove', '', Text) <> 0 then begin
    if not UninstallSilent then MsgBox(Text, mbError, MB_OK);
    Abort;
  end;
end;
