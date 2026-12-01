; CID Sxout Windows 安裝程式（Inno Setup 6.3 以上）
;
; 由 CI 以 /D 參數傳入：
;   AppVersion         顯示用版本，例如 1.2.0、1.2.0-rc.1、0.0.0-pr.12.34
;   AppVersionNumeric  檔案版本資訊，必須是 a.b.c.d 數字格式
;   Arch               x64 或 arm64
;   PublishDir         dotnet publish 的輸出資料夾（絕對路徑）
;   OutputDir          安裝檔輸出資料夾（絕對路徑）
;   OutputBaseName     安裝檔檔名（不含 .exe）

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef AppVersionNumeric
  #define AppVersionNumeric "0.0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef PublishDir
  #error 必須以 /DPublishDir=... 指定 dotnet publish 輸出資料夾
#endif
#ifndef OutputDir
  #define OutputDir "..\..\artifacts"
#endif
#ifndef OutputBaseName
  #define OutputBaseName "CID-Sxout-" + AppVersion + "-win-" + Arch + "-setup"
#endif

#define AppName "CID Sxout"
#define AppExeName "CidSxout.exe"

[Setup]
; AppId 用來辨識同一個程式以便升級，不可更改
AppId={{D9083929-4D44-4311-B2EB-F5923ECD46FC}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
VersionInfoVersion={#AppVersionNumeric}
VersionInfoProductName={#AppName}
VersionInfoProductTextVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; 預設安裝給目前使用者（不需系統管理員權限），安裝時可改為所有使用者
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseName}
SetupIconFile=..\..\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
