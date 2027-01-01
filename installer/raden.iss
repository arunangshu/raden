; The installer. It shows how to use Raden, then installs it.
; People who can act as administrator get Program Files and the app for everyone. Everyone else gets their own folder and is not asked for a password. Both can choose another folder.
; Raden itself starts it with /SILENT /UPDATE when somebody clicks Update: then there are no pages, only the progress.
#ifndef Version
  #error Please run build.ps1, which passes the version
#endif
#define Repo "https://github.com/arunangshu/raden"
; For tests: a copy with another number and another name leaves the real one alone.
#ifndef AppNumber
  #define AppNumber "{8C0B7C56-6C1E-4B0E-9C62-5D1F0E7A3B92}"
#endif
#ifndef AppTitle
  #define AppTitle "Raden"
#endif

[Setup]
AppId={{#AppNumber}
AppName={#AppTitle}
AppVersion={#Version}
AppVerName=Raden {#Version}
AppPublisher=Arunangshu Karmakar
AppPublisherURL={#Repo}
AppSupportURL={#Repo}/issues
VersionInfoVersion={#Version}
VersionInfoDescription=Raden Setup
DefaultDirName={autopf}\{#AppTitle}
DisableDirPage=no
DisableWelcomePage=no
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
InfoBeforeFile=credits.txt
OutputDir=..\dist
OutputBaseFilename=Raden-Setup-{#Version}
SetupIconFile=..\assets\raden.ico
UninstallDisplayIcon={app}\Raden.exe
UninstallDisplayName={#AppTitle}
#ifdef Quick
Compression=none
#else
Compression=lzma2/max
#endif
SolidCompression=yes
LZMAUseSeparateProcess=yes
WizardStyle=modern dark windows11 hidebevels
WizardSizePercent=130,130
WizardImageFile=img\side.png
WizardSmallImageFile=img\icon.png
WizardBackImageFile=img\back.png
CloseApplications=yes
SetupLogging=yes
RestartApplications=no

[Messages]
WelcomeLabel1=Raden 螺鈿
WelcomeLabel2=A music visualiser. Hatsune Miku dances to whatever your computer is playing.%n%nThe next pages show how to use it. Then you choose where to install it.
WizardInfoBefore=Credits and terms
InfoBeforeLabel=Raden is free for personal, non-commercial use.
InfoBeforeClickLabel=Click Next when you are ready to go on.
FinishedHeadingLabel=Raden is ready
FinishedLabel=Play some music, then start Raden. Move the mouse to see the menu, and press H for help.

[Tasks]
Name: desktopicon; Description: "Put a shortcut on the desktop"

[Files]
; The pictures come first. Setup has to unpack everything before them to show its first page.
Source: "img\scene.png"; Flags: dontcopy noencryption
Source: "img\menu.png"; Flags: dontcopy noencryption
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[InstallDelete]
Type: filesandordirs; Name: "{app}\shaders"

[Icons]
Name: "{autoprograms}\{#AppTitle}"; Filename: "{app}\Raden.exe"; Comment: "Music visualiser"
Name: "{autodesktop}\{#AppTitle}"; Filename: "{app}\Raden.exe"; Comment: "Music visualiser"; Tasks: desktopicon; Check: WantsDesktop

[Run]
Filename: "{app}\Raden.exe"; Description: "Start Raden now (full screen)"; Flags: postinstall nowait skipifsilent
Filename: "{app}\Raden.exe"; Flags: nowait runasoriginaluser; Check: IsUpdate

[UninstallDelete]
Type: dirifempty; Name: "{app}"

[Code]
const
  TOKEN_QUERY = 8;
  TokenElevationType = 18;
  ElevationLimited = 3;
  Gold = $6BC3F0;

function GetCurrentProcess: THandle; external 'GetCurrentProcess@kernel32.dll stdcall';
function OpenProcessToken(Process: THandle; Access: DWORD; var Token: THandle): BOOL; external 'OpenProcessToken@advapi32.dll stdcall';
function GetTokenInformation(Token: THandle; InfoClass: DWORD; var Info: DWORD; Len: DWORD; var Used: DWORD): BOOL; external 'GetTokenInformation@advapi32.dll stdcall';
function CloseHandle(H: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall';

{ An administrator's programs normally run with a limited token. That is how to recognise one without asking for anything. }
function UserIsAdmin: Boolean;
var
  Token: THandle;
  Kind, Used: DWORD;
begin
  Result := IsAdmin;
  if Result then
    Exit;
  if OpenProcessToken(GetCurrentProcess, TOKEN_QUERY, Token) then
  begin
    if GetTokenInformation(Token, TokenElevationType, Kind, 4, Used) then
      Result := Kind = ElevationLimited;
    CloseHandle(Token);
  end;
end;

function HasParam(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
      Result := True;
end;

function IsUpdate: Boolean;
begin
  Result := HasParam('/UPDATE');
end;

{ An update does not bring back a shortcut that somebody has deleted. }
function WantsDesktop: Boolean;
begin
  Result := not IsUpdate or FileExists(ExpandConstant('{autodesktop}\{#AppTitle}.lnk'));
end;

{ For everyone on this computer, or only for this user? An update stays where Raden is. }
function ForEveryone: Boolean;
begin
  Result := UserIsAdmin or (IsUpdate and RegKeyExists(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#AppNumber}_is1'));
end;

function InitializeSetup: Boolean;
var
  Code: Integer;
  Started, More: String;
begin
  Result := True;
  { The copy with administrator rights leaves a file for the one that started it, see below. }
  if IsAdminInstallMode and (ExpandConstant('{param:startedby}') <> '') then
    SaveStringToFile(ExpandConstant('{param:startedby}\raden-setup-started.txt'), 'yes', False);
  if IsAdminInstallMode or (WizardSilent and not IsUpdate) or HasParam('/CURRENTUSER') or not ForEveryone then
    Exit;
  More := '';
  if IsUpdate then
    More := ' /SILENT /UPDATE /RADEN="' + ExpandConstant('{param:raden}') + '"';
  { Start again with /ALLUSERS, which makes Setup ask for administrator rights and still start Raden as the normal user at the end.
    It goes through cmd because Windows can refuse a running Setup access to its own file ("Access is denied"), and then no question appears.
    The exit code cannot tell "no" to Windows from Cancel in Setup, so the file does. }
  Started := ExpandConstant('{tmp}\raden-setup-started.txt');
  repeat
    if not Exec(ExpandConstant('{cmd}'), '/s /c ""' + ExpandConstant('{srcexe}') + '" /ALLUSERS /STARTEDBY="' + ExpandConstant('{tmp}') + '"' + More + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) then
      Code := -1;
    Log('Setup with administrator rights: started ' + IntToStr(Ord(FileExists(Started))) + ', code ' + IntToStr(Code));
    { Raden is still open and tells what has happened when an update did not get its permission. }
    if FileExists(Started) or IsUpdate then
    begin
      Result := False;
      Exit;
    end;
  until MsgBox('Raden did not get administrator rights, so it cannot be installed in Program Files.' + #13#10#13#10 + 'Ask again? Choose No to install it only for you, in your own folder.', mbConfirmation, MB_YESNO) = IDNO;
end;

{ The file of Raden can be opened as soon as it is closed. Looks four times a second. }
function HasClosed(Looks: Integer): Boolean;
var
  F: TFileStream;
  Exe: String;
  I: Integer;
begin
  Exe := ExpandConstant('{app}\Raden.exe');
  Result := not FileExists(Exe);
  I := 0;
  while not Result and (I < Looks) do
  begin
    try
      F := TFileStream.Create(Exe, fmOpenReadWrite or fmShareExclusive);
      F.Free;
      Result := True;
    except
      Sleep(250);
      I := I + 1;
    end;
  end;
  Log('Raden has closed: ' + IntToStr(Ord(Result)) + ' after ' + IntToStr(I) + ' looks');
end;

{ Raden closes when it sees that the update really begins. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not IsUpdate then
    Exit;
  if ExpandConstant('{param:raden}') <> '' then
    SaveStringToFile(ExpandConstant('{param:raden}\raden-setup-started.txt'), 'yes', False);
  HasClosed(360);
end;

function AddText(Page: TWizardPage; const S: String; X, Y, W: Integer; Size: Integer; Color: TColor; Bold: Boolean): Integer;
var
  L: TNewStaticText;
begin
  L := TNewStaticText.Create(Page);
  L.Parent := Page.Surface;
  L.AutoSize := False;
  L.WordWrap := True;
  L.Left := X;
  L.Top := Y;
  L.Width := W;
  L.Font.Size := Size;
  if Bold then
    L.Font.Style := [fsBold];
  if Color <> 0 then
  begin
    L.StyleElements := L.StyleElements - [seFont];
    L.Font.Color := Color;
  end;
  L.Caption := S;
  L.AdjustHeight;
  Result := Y + L.Height;
end;

function AddPicture(Page: TWizardPage; const Name: String; X, Y, W, H: Integer): Integer;
var
  B: TBitmapImage;
begin
  ExtractTemporaryFile(Name);
  B := TBitmapImage.Create(Page);
  B.Parent := Page.Surface;
  B.PngImage.LoadFromFile(ExpandConstant('{tmp}\') + Name);
  B.Stretch := True;
  B.SetBounds(X, Y, W, H);
  Result := Y + H;
end;

procedure Row(Page: TWizardPage; const Key, What: String; X, W: Integer; var Y: Integer);
var
  K, A, B: Integer;
begin
  K := ScaleX(104);
  A := AddText(Page, Key, X, Y, K - ScaleX(6), 9, Gold, True);
  B := AddText(Page, What, X + K, Y, W - K, 9, 0, False);
  if A > B then B := A;
  Y := B + ScaleY(5);
end;

procedure InitializeWizard;
var
  P: TWizardPage;
  W, H, Y, PW, PH, X: Integer;
begin
  { 1: what it does }
  P := CreateCustomPage(wpWelcome, 'How to use Raden', 'Three steps, and there is nothing to set up');
  W := P.SurfaceWidth;
  H := P.SurfaceHeight;
  PH := H - ScaleY(118);
  PW := PH * 16 div 9;
  if PW > W then
  begin
    PW := W;
    PH := PW * 9 div 16;
  end;
  Y := AddPicture(P, 'scene.png', (W - PW) div 2, 0, PW, PH) + ScaleY(10);
  Row(P, '1. Play music', 'In Spotify, a browser or anything else. Raden listens to what the computer is playing.', 0, W, Y);
  Row(P, '2. Open Raden', 'It fills the screen and finds the beat by itself in a few seconds. Press Esc for a window.', 0, W, Y);
  Row(P, '3. Watch', 'Dance, scenery and colours follow the beat, the notes and the mood of the song.', 0, W, Y);

  { 2: menu and keys }
  P := CreateCustomPage(P.ID, 'The menu and the keys', 'Move the mouse to see the menu. Click the scene to hide it');
  PH := H;
  PW := PH * 693 div 613;
  if PW > W * 48 div 100 then
  begin
    PW := W * 48 div 100;
    PH := PW * 613 div 693;
  end;
  AddPicture(P, 'menu.png', 0, 0, PW, PH);
  X := PW + ScaleX(18);
  Y := 0;
  Row(P, 'Esc, F11', 'Window, full screen', X, W - X, Y);
  Row(P, '1 to 7, 0', 'Choose a scene, or automatic', X, W - X, Y);
  Row(P, 'M', 'Choose her moves', X, W - X, Y);
  Row(P, 'S', 'Computer, microphone or both', X, W - X, Y);
  Row(P, 'U', 'Play your own song or video', X, W - X, Y);
  Row(P, 'Ctrl + R', 'Record the music', X, W - X, Y);
  Row(P, 'N', 'Microphone: which song is this?', X, W - X, Y);
  Row(P, 'V', 'Next camera shot', X, W - X, Y);
  Row(P, 'Drag, wheel', 'Look around, zoom', X, W - X, Y);
  Row(P, 'O', 'In your file: every instrument', X, W - X, Y);
  Row(P, 'P', 'Save a picture', X, W - X, Y);
  Row(P, 'H', 'All keys', X, W - X, Y);

  { 3: good to know }
  P := CreateCustomPage(P.ID, 'Before you start', 'Please read the first point');
  Y := AddText(P, 'Flashing light', 0, 0, W, 11, Gold, True) + ScaleY(3);
  Y := AddText(P, 'Raden has flashes, fast motion and sudden bright bursts. It is not suitable for people with photosensitive epilepsy.', 0, Y, W, 9, 0, False) + ScaleY(14);
  Y := AddText(P, 'If she dances early or late', 0, Y, W, 11, Gold, True) + ScaleY(3);
  Y := AddText(P, 'Use Timing in the menu, or the Left and Right arrows, until it fits. Raden remembers this for each speaker or headphone. Bluetooth is usually late, so Raden adds some delay for it. A microphone has its own timing.', 0, Y, W, 9, 0, False) + ScaleY(14);
  Y := AddText(P, 'On a slower computer', 0, Y, W, 11, Gold, True) + ScaleY(3);
  Y := AddText(P, 'Quality adapts to your graphics card in the first seconds. You can also choose Low, Medium or High in the menu.', 0, Y, W, 9, 0, False) + ScaleY(14);
  Y := AddText(P, 'Privacy', 0, Y, W, 11, Gold, True) + ScaleY(3);
  AddText(P, 'All analysis runs on your computer. Raden uses the internet when it starts, to ask GitHub for a newer version, and when you search for a song, download one, or let Shazam name what the microphone hears. Shazam gets a fingerprint, never the sound. Raden records only when you press Record.', 0, Y, W, 9, 0, False);
end;

{ Without administrator rights a protected folder cannot work, so say so here and not halfway through. }
function CanWrite(Dir: String): Boolean;
var
  Probe, Made: String;
begin
  Dir := RemoveBackslashUnlessRoot(Dir);
  while (Dir <> '') and not DirExists(Dir) and (ExtractFileDir(Dir) <> Dir) do
    Dir := ExtractFileDir(Dir);
  Probe := AddBackslash(Dir) + 'raden-setup-test.tmp';
  Made := '';
  Result := SaveStringToFile(Probe, Made, False);
  if Result then
    DeleteFile(Probe);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectDir) and not CanWrite(WizardDirValue) then
  begin
    MsgBox('Raden cannot be installed in this folder without administrator rights. Please choose another one.', mbInformation, MB_OK);
    Result := False;
  end;
end;

var
  DataFolder: String;
  ByRaden, Removed: Boolean;

{ Raden starts the uninstaller itself with /SILENT /RADEN="its folder for settings", after it has asked and said goodbye. It closes when it sees the file.
  The folder comes from Raden because somebody else may have given the permission, whose own settings are not meant. }
function InitializeUninstall: Boolean;
var
  Given: String;
  Looks: Integer;
begin
  Result := True;
  Given := RemoveBackslashUnlessRoot(ExpandConstant('{param:raden}'));
  ByRaden := Given <> '';
  DataFolder := ExpandConstant('{localappdata}\Raden');
  Looks := 4;
  if ByRaden then
  begin
    if (CompareText(ExtractFileName(Given), 'Raden') = 0) and FileExists(Given + '\raden.log') then
      DataFolder := Given;
    SaveStringToFile(Given + '\raden-bye.txt', 'yes', False);
    Looks := 80;
  end;
  while not HasClosed(Looks) do
  begin
    if UninstallSilent and not ByRaden then
      Exit;
    case MsgBox('Raden is still open. Please close it and choose Retry.' + #13#10#13#10 + 'Ignore removes what can be removed now.', mbInformation, MB_ABORTRETRYIGNORE) of
      IDABORT:
        begin
          Result := False;
          Exit;
        end;
      IDIGNORE:
        Exit;
    end;
    Looks := 4;
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usDone then
    Removed := True;
  if Step <> usPostUninstall then
    Exit;
  { unfinished splits, fetched programs and a stored sign-in are of no use without Raden; the library in Downloads stays }
  DelTree(DataFolder + '\parts', True, True, True);
  DelTree(DataFolder + '\tools', True, True, True);
  DelTree(DataFolder + '\player', True, True, True);
  DelTree(DataFolder + '\update', True, True, True);
  DeleteFile(DataFolder + '\youtube.bin');
  if not DirExists(DataFolder) then
    Exit;
  if HasParam('/SETTINGS') then
    DelTree(DataFolder, True, True, True)
  else if not UninstallSilent then
    if MsgBox('Also delete your Raden settings? Pictures you saved are kept.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(DataFolder, True, True, True);
end;

procedure DeinitializeUninstall;
begin
  if ByRaden and Removed then
    MsgBox('Raden has been removed. Your songs are still in Downloads\Raden.' + #13#10#13#10 + 'Thank you for listening. You are welcome back at any time.', mbInformation, MB_OK);
end;
