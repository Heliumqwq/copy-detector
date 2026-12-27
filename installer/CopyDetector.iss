; 复制检测器 - Inno Setup 安装脚本
; 编译：ISCC.exe installer\CopyDetector.iss（需先运行 dotnet publish 生成 ..\build\publish\CopyDetector.exe）

#define MyAppName "复制检测器"
#define MyAppVersion "1.0.0"
#define MyAppExeName "CopyDetector.exe"

[Setup]
AppId={{8E2C1F6A-5B0D-4D8E-9B3C-7A1F2D4E6C90}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} 简洁版
AppPublisher=Heliumqwq
VersionInfoVersion=1.0.0.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} 简洁版安装程序
VersionInfoCompany=Heliumqwq
VersionInfoCopyright=Copyright (C) 2026 Heliumqwq
DefaultDirName={autopf}\CopyDetector
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=CopyDetector-Setup-Simple
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ShowLanguageDialog=no
CloseApplications=yes
RestartApplications=no
AppMutex=CopyDetector.SingleInstance
SetupLogging=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "autostart"; Description: "开机自启动（登录后自动运行）"; GroupDescription: "安装选项："; Flags: checkedonce
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "安装选项："; Flags: unchecked

[Files]
Source: "..\build\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "CopyDetector"; ValueData: """{app}\{#MyAppExeName}"" --tray"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\reg.exe"; Parameters: "delete ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v CopyDetector /f"; Flags: runhidden; RunOnceId: "RemoveCopyDetectorAutostart"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\CopyDetector"
