; Inno Setup 6 script – S.Y PC OPTIMIZER AI
; Built by build\build.ps1:  ISCC /DAppVersion=1.0.0 /DSourceDir=... /DOutputDir=... /DArch=x64compatible|arm64 /DRid=win-x64|win-arm64 SYOptimizer.iss
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif
#ifndef Arch
  #define Arch "x64compatible"
#endif
#ifndef Rid
  #define Rid "win-x64"
#endif

[Setup]
AppId={{6B0F3C2E-5D7A-4E8B-9C1D-53595054524B}
AppName=S.Y PC OPTIMIZER AI
AppVersion={#AppVersion}
AppVerName=S.Y PC OPTIMIZER AI {#AppVersion}
AppPublisher=S.Y Phone Truck
AppPublisherURL=https://phonetruck.co.il
AppSupportURL=https://phonetruck.co.il
AppSupportPhone=052-546-6304
AppCopyright=© S.Y Phone Truck
DefaultDirName={autopf}\SY PC Optimizer
DefaultGroupName=S.Y PC OPTIMIZER AI
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=SYOptimizer-{#AppVersion}-{#Rid}-setup
SetupIconFile=..\src\SY.Optimizer.App\Assets\app.ico
UninstallDisplayIcon={app}\SYOptimizer.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed={#Arch}
ArchitecturesInstallIn64BitMode={#Arch}
MinVersion=10.0.17763
; Installing to Program Files needs admin once; the program itself runs as a normal user and asks for elevation only when an approved action needs it.
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
LicenseFile=..\LICENSE.txt

[Languages]
Name: "hebrew"; MessagesFile: "compiler:Languages\Hebrew.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "installed.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\S.Y PC OPTIMIZER AI"; Filename: "{app}\SYOptimizer.exe"
Name: "{autoprograms}\S.Y PC OPTIMIZER AI – מדריך למשתמש"; Filename: "{app}\user-guide.md"
Name: "{autodesktop}\S.Y PC OPTIMIZER AI"; Filename: "{app}\SYOptimizer.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\SYOptimizer.exe"; Description: "{cm:LaunchProgram,S.Y PC OPTIMIZER AI}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Remove only the scheduled scans this program created (folder "SY PC Optimizer"). User data in %LOCALAPPDATA%\SYOptimizer is kept.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""SY PC Optimizer\DAILY"" /F"; Flags: runhidden; RunOnceId: "DelDaily"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""SY PC Optimizer\WEEKLY"" /F"; Flags: runhidden; RunOnceId: "DelWeekly"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""SY PC Optimizer\MONTHLY"" /F"; Flags: runhidden; RunOnceId: "DelMonthly"
