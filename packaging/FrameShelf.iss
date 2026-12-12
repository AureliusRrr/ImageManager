[Setup]
AppId={{8D0811A0-5CEB-4D3E-9FEB-747D172B0F63}
AppName=FrameShelf
AppVersion={#ReleaseVersion}
AppPublisher=FrameShelf
DefaultDirName={localappdata}\Programs\FrameShelf
DefaultGroupName=FrameShelf
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableDirPage=auto
UsePreviousAppDir=yes
WizardStyle=classic
SetupIconFile=..\src\branding\FrameShelf-studio.ico
ShowLanguageDialog=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes
UninstallDisplayIcon={app}\FrameShelf.exe
SetupLogging=yes
Compression=lzma2
SolidCompression=yes
OutputDir={#ReleaseDirectory}
OutputBaseFilename=FrameShelf-{#ReleaseVersion}-x64-Setup
VersionInfoVersion={#ReleaseVersion}.0

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "{#ChineseMessages}"

[CustomMessages]
en.LegacyMsi=An older FrameShelf MSI is still installed. Uninstall FrameShelf in Windows Settings > Apps first, then run this installer again. Your library, favorites, and original pictures are not removed. You can select the former installation folder again.
zh.LegacyMsi=检测到旧版帧集（MSI）。请先在 Windows“设置 → 应用”中卸载旧版帧集，再运行此安装向导。图库、收藏和原图不会被删除；你可以重新选择原安装目录。
en.NewerVersion=A newer version of FrameShelf is already installed.
zh.NewerVersion=已安装更新版本的帧集。
en.LibraryDirectory=Choose an installation folder separate from your existing FrameShelf library.
zh.LibraryDirectory=请选择独立的程序目录，不要选用现有帧集图库目录。

en.ExistingDirectory=Uninstall the current FrameShelf program first to change its installation folder.
zh.ExistingDirectory=升级会保留原安装目录。若要更换目录，请先卸载当前程序，再重新安装。

[Files]
Source: "{#PayloadDirectory}\FrameShelf.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDirectory}\FrameShelfWebp.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDirectory}\WebP-Notices.txt"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "content\QuickStart.txt"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "..\prototype\art\study-1.jpg"; DestDir: "{app}\samples"; DestName: "Sample.jpg"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\FrameShelf"; Filename: "{app}\FrameShelf.exe"; WorkingDir: "{app}"

[Registry]
Root: HKCU; Subkey: "Software\FrameShelf\Inno"; ValueType: string; ValueName: "Version"; ValueData: "{#ReleaseVersion}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\FrameShelf\Inno"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"
Root: HKCU; Subkey: "Software\FrameShelf\Inno"; ValueType: string; ValueName: "PackagePath"; ValueData: "{srcexe}"
Root: HKCU; Subkey: "Software\Classes\Applications\FrameShelf.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "FrameShelf"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\FrameShelf.exe\shell\open\command"; ValueType: string; ValueData: """{app}\FrameShelf.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\FrameShelf.Image"; ValueType: string; ValueData: "FrameShelf Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\FrameShelf.Image\DefaultIcon"; ValueType: string; ValueData: """{app}\FrameShelf.exe"",0"
Root: HKCU; Subkey: "Software\Classes\FrameShelf.Image\shell\open\command"; ValueType: string; ValueData: """{app}\FrameShelf.exe"" ""%1"""
Root: HKCU; Subkey: "Software\FrameShelf\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "FrameShelf"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\FrameShelf\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "FrameShelf local image library"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "FrameShelf"; ValueData: "Software\FrameShelf\Capabilities"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\Applications\FrameShelf.exe\SupportedTypes"; ValueName: ".jpg"; ValueType: string
Root: HKCU; Subkey: "Software\Classes\.jpg\OpenWithProgids"; ValueName: "FrameShelf.Image"; ValueType: string; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\FrameShelf\Capabilities\FileAssociations"; ValueName: ".jpg"; ValueType: string; ValueData: "FrameShelf.Image"
Root: HKCU; Subkey: "Software\Classes\Applications\FrameShelf.exe\SupportedTypes"; ValueName: ".jpeg"; ValueType: string
Root: HKCU; Subkey: "Software\Classes\.jpeg\OpenWithProgids"; ValueName: "FrameShelf.Image"; ValueType: string; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\FrameShelf\Capabilities\FileAssociations"; ValueName: ".jpeg"; ValueType: string; ValueData: "FrameShelf.Image"
Root: HKCU; Subkey: "Software\Classes\Applications\FrameShelf.exe\SupportedTypes"; ValueName: ".png"; ValueType: string
Root: HKCU; Subkey: "Software\Classes\.png\OpenWithProgids"; ValueName: "FrameShelf.Image"; ValueType: string; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\FrameShelf\Capabilities\FileAssociations"; ValueName: ".png"; ValueType: string; ValueData: "FrameShelf.Image"
Root: HKCU; Subkey: "Software\Classes\Applications\FrameShelf.exe\SupportedTypes"; ValueName: ".webp"; ValueType: string
Root: HKCU; Subkey: "Software\Classes\.webp\OpenWithProgids"; ValueName: "FrameShelf.Image"; ValueType: string; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\FrameShelf\Capabilities\FileAssociations"; ValueName: ".webp"; ValueType: string; ValueData: "FrameShelf.Image"

[Code]
function SetupBlock(const MessageId: String): Boolean;
begin
  Log(CustomMessage(MessageId));
  SuppressibleMsgBox(CustomMessage(MessageId), mbError, MB_OK, IDOK);
  Result := False;
end;

function InitializeSetup: Boolean;
var
  Installed: String;
  CurrentVersion, NewVersion: Int64;
begin
  Result := True;
  // Never let both uninstallers own the same program files and associations.
  if RegValueExists(HKCU, 'Software\FrameShelf\Install', 'InstallPath') then
  begin
    Result := SetupBlock('LegacyMsi');
    Exit;
  end;
  if RegQueryStringValue(HKCU, 'Software\FrameShelf\Inno', 'Version', Installed) and
     StrToVersion(Installed + '.0', CurrentVersion) and
     StrToVersion('{#ReleaseVersion}.0', NewVersion) and
     (ComparePackedVersion(CurrentVersion, NewVersion) > 0) then
    Result := SetupBlock('NewerVersion');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Target, LibraryFolder, InstalledFolder: String;
begin
  Result := '';
  Target := AddBackslash(ExpandFileName(WizardDirValue));
  LibraryFolder := AddBackslash(ExpandConstant('{localappdata}\FrameShelf'));
  if CompareText(Copy(Target, 1, Length(LibraryFolder)), LibraryFolder) = 0 then
    Result := CustomMessage('LibraryDirectory')
  else if RegQueryStringValue(HKCU, 'Software\FrameShelf\Inno', 'InstallPath', InstalledFolder) and
          (CompareText(Target, AddBackslash(ExpandFileName(InstalledFolder))) <> 0) then
    Result := CustomMessage('ExistingDirectory');
end;
