; Inno Setup 7 安装脚本 — RW.VideoDownloader

; ==================== 应用基本信息 ====================
#define MyAppName "RW.VideoDownloader"
#define MyAppDisplayName "RW.VideoDownloader"
#define MyAppPublisher "RainbowWolfer"
#define MyAppCompanyName "RainbowWolfer"
#define MyAppURL "https://github.com/RainbowWolfer"
#define MyAppExeName "RW.VideoDownloader.exe"
#define MyAppId "{{4249A9F6-ABF1-4D27-B778-9E7A28AB36BF}"
#define FileDescription "RW.VideoDownloader Installer"
#define FileVersion GetDateTimeString('yyyy.mm.dd.HHnn', '', '')
#define CopyrightYear "2026"

; ==================== 构建产物路径 ====================
#define BuildOutputDir ".\..\Source\RW.VideoDownloader\bin\Release\net10.0\win-x64\publish"
#define MainExePath BuildOutputDir + "\" + MyAppExeName
#define MyAppVersion GetVersionNumbersString(MainExePath)

; ==================== 安装包输出 ====================
#define SetupOutputDir ".\Setup Files"
#define SetupOutputBaseFilename MyAppName + "_V" + MyAppVersion + "_Win64_Installer"

; ==================== 用户数据目录（卸载可选删除） ====================
#define MyAppDataDir "{localappdata}\" + MyAppCompanyName + "\" + MyAppName

[Setup]
AppId={#MyAppId}
AppName={#MyAppDisplayName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

VersionInfoVersion={#FileVersion}
VersionInfoCompany={#MyAppCompanyName}
VersionInfoDescription={#FileDescription}
VersionInfoCopyright=Copyright (C) {#CopyrightYear} {#MyAppPublisher}

DefaultDirName={autopf}\{#MyAppCompanyName}\{#MyAppName}
SetupIconFile=.\..\Source\RW.VideoDownloader\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ChangesAssociations=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto
OutputDir={#SetupOutputDir}
OutputBaseFilename={#SetupOutputBaseFilename}
SolidCompression=yes
WizardStyle=modern dynamic

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

#include "UninstallEx_Languages.iss"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
Type: filesandordirs; Name: "{app}\runtimes"
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\{#MyAppExeName}"

[Files]
Source: "{#BuildOutputDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.xml"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppCompanyName}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppDisplayName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

#include "CodeDependencies.iss"

[Code]
function InitializeSetup: Boolean;
begin
  Dependency_AddDotNet100;
  Result := True;
end;

#include "UninstallEx.iss"
