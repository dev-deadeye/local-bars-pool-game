; Установщик Local Bar's Pool (Inno Setup 6).
; Сборка: ISCC.exe Installer\LocalBarsPool.iss  (берёт готовую сборку игрока из Builds\Online)

#define AppName "Local Bar's Pool"
#define AppVersion "1.1.1"
#define AppExe "Local Bar's Pool.exe"
#define BuildDir "..\Builds\Online"

[Setup]
AppId={{F016AF52-FD32-4A17-8161-9FE3D8A05FA7}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=dev-deadeye
AppPublisherURL=https://github.com/dev-deadeye
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Local Bars Pool
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Без прав администратора по умолчанию: ставится в профиль пользователя, можно выбрать «для всех»
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\Builds
OutputBaseFilename=LocalBarsPool-v{#AppVersion}-Setup
SetupIconFile=art\icon.ico
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern
WizardImageFile=art\wizard-100.bmp,art\wizard-150.bmp,art\wizard-200.bmp
WizardSmallImageFile=art\small-100.bmp,art\small-150.bmp,art\small-200.bmp
WizardImageStretch=no
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#BuildDir}\*"; DestDir: "{app}"; Excludes: "*_DoNotShip"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
