; GlassTunnel Beta 安装包脚本（Inno Setup 6）
; 编译前先运行仓库根目录 publish.ps1，生成 artifacts\publish\framework。

#define MyAppName "GlassTunnel"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "GlassTunnel contributors"
#define MyAppExeName "GlassTunnel.exe"
#define MyAppId "{{7C3E1B2A-5F4D-4A8E-9C1B-2D6F7A8B9C01}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\GlassTunnel
DefaultGroupName=GlassTunnel
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts\installer
OutputBaseFilename=GlassTunnel-{#MyAppVersion}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标："

[Files]
Source: "..\artifacts\publish\framework\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\GlassTunnel"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\GlassTunnel"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "启动 GlassTunnel"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\GlassTunnelData"
