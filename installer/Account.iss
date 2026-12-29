// Setup installs a per-user shortcut, startup value and interactive task.
// Reject elevation using another account's credentials.
function QuerySession(Server: THandle; SessionId: DWORD; Field: Integer;
  var Buffer: DWORD_PTR; var Bytes: DWORD): BOOL;
  external 'WTSQuerySessionInformationW@wtsapi32.dll stdcall';
procedure FreeSessionBuffer(Buffer: DWORD_PTR);
  external 'WTSFreeMemory@wtsapi32.dll stdcall';
function CopySessionText(Dest: String; Source: DWORD_PTR; Count: Integer): DWORD_PTR;
  external 'lstrcpynW@kernel32.dll stdcall';
function ReadAttributes(FileName: String): DWORD;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function IsRedirected(const FileName: String): Boolean;
var
  Attr: DWORD;
begin
  Attr := ReadAttributes(FileName);
  Result := (Attr <> $FFFFFFFF) and ((Attr and FileAttributeReparsePoint) <> 0);
end;

function SessionText(Field: Integer): String;
var
  Buffer: DWORD_PTR;
  Bytes: DWORD;
begin
  Result := '';
  if not QuerySession(0, $FFFFFFFF, Field, Buffer, Bytes) then Exit;
  try
    if Bytes < 4 then Exit;
    Result := StringOfChar(' ', Bytes div 2);
    CopySessionText(Result, Buffer, Bytes div 2);
    SetLength(Result, (Bytes div 2) - 1);
  finally
    FreeSessionBuffer(Buffer);
  end;
end;

function SameInteractiveAccount: Boolean;
var
  Service: Variant;
  Login, Domain: String;
begin
  Result := False;
  try
    Service := CreateOleObject('Schedule.Service');
    Service.Connect;
    Login := SessionText(5);
    Domain := SessionText(7);
    Result := (Login <> '') and (Domain <> '') and
      (CompareText(Login, Service.ConnectedUser) = 0) and
      (CompareText(Domain, Service.ConnectedDomain) = 0);
  except
    Log(GetExceptionMessage);
  end;
  if not Result then
    SuppressibleMsgBox('Run Setup from the signed-in administrator account. Check that Task Scheduler is available.', mbError, MB_OK, IDOK);
end;
