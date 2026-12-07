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
DisableProgramGroupPage=yes
; Installs for the current user without admin; the first page offers "install for all users" too.
PrivilegesRequired=lowest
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
