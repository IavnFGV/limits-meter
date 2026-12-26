[Code]
{ The same as in Busy Garden v0.12.0, included at the end of limits-meter.iss. }
{ Tells the window of the installation how much is done, also when Setup is not seen. Without /PROGRESS it does nothing. }
var
  DoneShare: Integer;

<event('CurInstallProgressChanged')>
procedure TellProgress(CurProgress, MaxProgress: Integer);
var
  Share: Integer;
  Target: String;
begin
  Target := ExpandConstant('{param:PROGRESS|}');
  if (Target = '') or (MaxProgress <= 0) then exit;
  Share := Round(CurProgress * 100.0 / MaxProgress);
  if Share = DoneShare then exit;
  { Somebody is reading it now: the next one comes soon. }
  if SaveStringToFile(Target, IntToStr(Share), False) then DoneShare := Share;
end;
