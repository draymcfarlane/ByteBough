; ByteBough installer, built with Inno Setup 6.
; Don't run this directly: installer/build-installer.ps1 publishes the app first and passes
;   /DAppVersion=1.2.3        the version shown in Apps & features
;   /DSourceDir=<folder>      the `dotnet publish` output to package

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

; Windows' file version must be plain numbers, so "0.1.0-ci.7" becomes "0.1.0" there.
#define DashPos Pos("-", AppVersion)
#if DashPos > 0
  #define NumericVersion Copy(AppVersion, 1, DashPos - 1)
#else
  #define NumericVersion AppVersion
#endif

[Setup]
; AppId identifies ByteBough to Windows across versions, so upgrades replace the old install. Never change it.
AppId={{BD4B1E43-D865-4201-8F7F-1CA2A0FA24BF}
AppName=ByteBough
AppVersion={#AppVersion}
AppVerName=ByteBough {#AppVersion}
AppPublisher=Koocies
AppPublisherURL=https://github.com/draymcfarlane/ByteBough
AppSupportURL=https://github.com/draymcfarlane/ByteBough/issues
VersionInfoVersion={#NumericVersion}
; {autopf} is "Program Files" for an all-users install, or %LOCALAPPDATA%\Programs for "just me".
DefaultDirName={autopf}\ByteBough
; A first install asks where to put ByteBough (any local drive works; settings and saved scans live in
; %LOCALAPPDATA%\ByteBough either way). Updates go into the same folder without asking, so they never
; leave an old copy behind. To move ByteBough, uninstall it and install again.
DisableDirPage=auto
DisableProgramGroupPage=yes
; Installs for all users (Program Files, so Windows asks for admin); the first page offers "only for me" too.
; Fast scan's admin helper is ByteBough.exe itself, so it only runs from an all-users install: a "just me"
; folder can be changed by any program running as you, which could then swap the file and be given admin.
; Updates keep whichever was chosen (ByteBough's updater passes /ALLUSERS or /CURRENTUSER).
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile=..\src\ByteBough.App\Assets\ByteBough.ico
UninstallDisplayIcon={app}\ByteBough.exe
UninstallDisplayName=ByteBough
WizardStyle=modern
OutputBaseFilename=ByteBough-Setup
Compression=lzma2/max
SolidCompression=yes
; Asks a running ByteBough to close before files are replaced.
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Debug symbols (*.pdb) are about half the publish folder and nothing loads them at runtime.
Source: "{#SourceDir}\*"; Excludes: "*.pdb"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\ByteBough"; Filename: "{app}\ByteBough.exe"
Name: "{autodesktop}\ByteBough"; Filename: "{app}\ByteBough.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ByteBough.exe"; Description: "{cm:LaunchProgram,ByteBough}"; Flags: nowait postinstall skipifsilent
; ByteBough's own updater runs Setup silently with /RELAUNCH=1, then closes. This opens it again afterwards,
; as the signed-in user (never as admin, even when the update was installed for everyone).
Filename: "{app}\ByteBough.exe"; Flags: nowait runasoriginaluser; Check: RelaunchAfterUpdate

; Uninstalling removes only what's listed above. Settings, saved scans and the clean-up log in
; %LOCALAPPDATA%\ByteBough are never touched.

[Code]
function RelaunchAfterUpdate: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

// True when Setup can create a folder where the chosen one would go. The chosen folder usually doesn't
// exist yet, so this tries the nearest folder above it that does. (A folder, not a file: Windows lets
// anyone make folders in C:\ but not files.)
function CanCreateFolderIn(Dir: String): Boolean;
var
  Parent, Probe: String;
begin
  Result := False;
  while not DirExists(Dir) do
  begin
    Parent := ExtractFileDir(Dir);
    if (Parent = '') or (Parent = Dir) then
      Exit;
    Dir := Parent;
  end;
  Probe := AddBackslash(Dir) + 'ByteBough-setup-check.tmp';
  RemoveDir(Probe);
  Result := CreateDir(Probe);
  if Result then
    RemoveDir(Probe);
end;

// A "just me" install runs without admin rights, so it can't write to folders like C:\Program Files.
// Say so on the folder page, before anything is copied, instead of failing halfway with "Access is denied".
// (Silent installs pass through here too and stop with this message in the log.)
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectDir) and not IsAdminInstallMode and not CanCreateFolderIn(WizardDirValue) then
  begin
    SuppressibleMsgBox('Windows only lets administrators install into this folder:' + #13#10 + WizardDirValue + #13#10#13#10 +
      'Choose a different folder, or close Setup, run it again and choose "Install for all users".',
      mbError, MB_OK, IDOK);
    Result := False;
  end;
end;
