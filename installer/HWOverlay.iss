; Installer of HWOverlay. Built by tools\build-installer.ps1, which publishes the program into {#Files} first.
; ISCC /DAppVersion=1.2.3 /DFiles=<folder> /O<output folder> installer\HWOverlay.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Files
  #define Files "..\artifacts\installer\files"
#endif

; PawnIO is downloaded from its official release, not shipped inside: its licence does not allow that.
; Pinned to one release and checked by SHA-256, because the file runs with administrator rights.
#define PawnIOVersion "2.2.0"
#define PawnIOUrl "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe"
#define PawnIOSha256 "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"

[Setup]
AppId={{5B0E4C2A-7E1D-4F3B-9C61-2A8F3D9E6B47}
AppName=HWOverlay
AppVersion={#AppVersion}
AppVerName=HWOverlay {#AppVersion}
AppPublisher=StasEdward
AppPublisherURL=https://github.com/StasEdward/HWOverlay
AppSupportURL=https://github.com/StasEdward/HWOverlay/issues
AppUpdatesURL=https://github.com/StasEdward/HWOverlay/releases
VersionInfoVersion={#AppVersion}
; Only Program Files: the overlay starts at logon with administrator rights, so a folder that
; ordinary programs can write to would let them replace it.
DefaultDirName={autopf}\HWOverlay
DisableDirPage=yes
DefaultGroupName=HWOverlay
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
CloseApplications=no
WizardStyle=modern
SetupIconFile=..\src\HWOverlay.App\app.ico
UninstallDisplayIcon={app}\HWOverlay.exe
UninstallDisplayName=HWOverlay
LicenseFile=..\LICENSE
OutputBaseFilename=HWOverlay-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "pawnio"; Description: "Download and install the PawnIO {#PawnIOVersion} driver (3.4 MB from github.com). Without it there are no CPU temperatures and no motherboard sensors"; Check: PawnIONeeded
Name: "autostart"; Description: "Start HWOverlay when I sign in to Windows"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#Files}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\HWOverlay"; Filename: "{app}\HWOverlay.exe"
Name: "{autoprograms}\HWOverlay panel settings"; Filename: "{app}\HWOverlay.Settings.exe"
Name: "{autodesktop}\HWOverlay"; Filename: "{app}\HWOverlay.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\HWOverlay.exe"; Parameters: "--autostart on"; StatusMsg: "Turning on start with Windows…"; Tasks: autostart; Flags: runhidden waituntilterminated
; A postinstall entry runs as the original, not elevated user by default. CreateProcess cannot elevate,
; and the overlay requires administrator rights, so it would fail with code 740.
Filename: "{app}\HWOverlay.exe"; Description: "Start HWOverlay"; Flags: postinstall nowait skipifsilent runascurrentuser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM HWOverlay.exe"; Flags: runhidden; RunOnceId: "StopOverlay"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM HWOverlay.Settings.exe"; Flags: runhidden; RunOnceId: "StopSettings"
Filename: "{app}\HWOverlay.exe"; Parameters: "--autostart off"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAutostart"

[UninstallDelete]
Type: files; Name: "{app}\autostart.xml"

[Code]
const
  PawnIOKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO';
  RebootRequired = 3010;

var
  DownloadPage: TDownloadWizardPage;
  PawnIOReady: Boolean;

{ Installed version of PawnIO, or an empty string. }
function InstalledPawnIO: String;
begin
  if not RegQueryStringValue(HKLM64, PawnIOKey, 'DisplayVersion', Result) then
    Result := '';
end;

{ Absent or older than the release this version of HWOverlay was tested with. }
function PawnIONeeded: Boolean;
var
  Installed, Wanted: Int64;
begin
  Result := not StrToVersion(InstalledPawnIO, Installed);
  if not Result and StrToVersion('{#PawnIOVersion}', Wanted) then
    Result := ComparePackedVersion(Installed, Wanted) < 0;
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage('Downloading PawnIO', 'The PawnIO driver is being downloaded from github.com.', @OnDownloadProgress);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or not WizardIsTaskSelected('pawnio') then
    Exit;

  DownloadPage.Clear;
  DownloadPage.Add('{#PawnIOUrl}', 'PawnIO_setup.exe', '{#PawnIOSha256}');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      PawnIOReady := True;
    except
      if DownloadPage.AbortedByUser then
        Result := False
      else
        Result := SuppressibleMsgBox(
          'PawnIO could not be downloaded: ' + GetExceptionMessage + #13#10#13#10 +
          'Continue without the driver? HWOverlay will work, but without CPU temperatures and motherboard sensors. ' +
          'You can install PawnIO later from pawnio.eu.',
          mbError, MB_YESNO, IDYES) = IDYES;
    end;
  finally
    DownloadPage.Hide;
  end;
end;

procedure StopProgram(const Name: String);
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ' + Name, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

{ Before the files are copied: a running overlay holds them, and the driver must be there when it starts. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  StopProgram('HWOverlay.exe');
  StopProgram('HWOverlay.Settings.exe');
  if not PawnIOReady then
    Exit;

  WizardForm.PreparingLabel.Caption := 'Installing the PawnIO driver…';
  if not Exec(ExpandConstant('{tmp}\PawnIO_setup.exe'), '-install -silent', '', SW_SHOW, ewWaitUntilTerminated, Code) then
    Code := -1;
  if Code = RebootRequired then
    NeedsRestart := True
  else if Code <> 0 then
    SuppressibleMsgBox(
      'The PawnIO installer ended with code ' + IntToStr(Code) + '. HWOverlay will be installed, ' +
      'but without the driver it cannot show CPU temperatures and motherboard sensors. Try installing PawnIO from pawnio.eu.',
      mbError, MB_OK, IDOK);
end;
