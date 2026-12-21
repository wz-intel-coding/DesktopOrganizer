; Desktop Organizer V1.0.1 Inno Setup 安装脚本（按用户安装，无需管理员权限）
; 使用步骤：
;   1. 运行 installer\publish.ps1 生成 win-x64 自包含发布目录
;   2. 使用 Inno Setup 6 编译本脚本（ISCC.exe installer\DesktopOrganizer.iss），输出至 dist\DesktopOrganizer-Setup-1.0.1.exe

#define MyAppName "Desktop Organizer"
#define MyAppVersion "1.0.1"
#define MyAppPublisher "wz-intel-coding"
#define MyAppExeName "DesktopOrganizer.exe"
#define MyPublishDir "..\src\DesktopOrganizer.App\bin\Release\net10.0-windows\win-x64\publish"

[Setup]
AppId={{8F1E7C42-3B2C-4D0A-9C6E-2A9F6C5D1B70}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\DesktopOrganizer
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=DesktopOrganizer-Setup-1.0.1
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "{#MyPublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#MyAppExeName}"; Flags: runhidden; RunOnceId: "StopApp"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    { 卸载清理：移除 M5.1 开机启动注册表项（当前用户 Run 项） }
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'DesktopOrganizer');
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    { 用户数据默认保留，可由用户选择是否一并删除 }
    UserDataDir := ExpandConstant('{userappdata}\DesktopOrganizer');
    if DirExists(UserDataDir) then
    begin
      if SuppressibleMsgBox('是否同时删除 Desktop Organizer 的用户数据（分组配置、数据库、日志）？' + #13#10 +
                '选择“否”将保留数据，便于以后重新安装时恢复。', mbConfirmation, MB_YESNO, IDNO) = IDYES then
      begin
        DelTree(UserDataDir, True, True, True);
      end;
    end;
  end;
end;
