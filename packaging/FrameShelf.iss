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

en.UninstallFileBusy=Close the FrameShelf uninstall window, wait for it to exit, then retry. If you cannot find the window, save your work and restart Windows before trying again. Setup has not changed the installed files.
zh.UninstallFileBusy=帧集的卸载文件仍被占用。请关闭帧集卸载窗口，等待卸载程序退出后重试。若找不到窗口，请保存工作并重启 Windows 后再安装。安装程序尚未更改已安装的文件。
en.UninstallFileAccess=Windows cannot update the FrameShelf uninstall files. Close the FrameShelf uninstaller and check write access to the installation folder before retrying.
zh.UninstallFileAccess=Windows 无法更新帧集的卸载文件。请关闭帧集卸载程序，并检查安装目录的写入权限后重试。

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

{ The generated uninstaller is outside [Files]. Restart Manager may miss it
  and a late rename failure rolls back existing shortcuts and associations. }
{ Inno Setup 6.7 uses 32-bit script handles even for an x64 payload. }
function OpenForProbe(FileName: String; Access, Share: Cardinal;
  Security: LongInt; Disposition, Flags: Cardinal; Template: LongInt): LongInt;
  external 'CreateFileW@kernel32.dll stdcall setuponly';
function CloseProbe(Handle: LongInt): Integer;
  external 'CloseHandle@kernel32.dll stdcall setuponly';

const
  ProbeWriteAccess = $40000000;
  ProbeDeleteAccess = $00010000;
  ProbeShareAll = 7;
  ProbeExisting = 3;

function CheckUninstallFile(const Path: String; ReplaceFile: Boolean): String;
var
  Access: Cardinal;
  Handle: LongInt;
  ErrorCode: Integer;
begin
  Result := '';
  Access := ProbeWriteAccess;
  if ReplaceFile then
    Access := Access or ProbeDeleteAccess;
  { Opening an existing file does not truncate, create or delete it. A running
    executable can allow DELETE access while still refusing write access. }
  Handle := OpenForProbe(Path, Access, ProbeShareAll, 0, ProbeExisting, 0, 0);
  if Handle <> -1 then
  begin
    CloseProbe(Handle);
    Exit;
  end;
  ErrorCode := DLLGetLastError;
  if (ErrorCode = 2) or (ErrorCode = 3) then
    Exit;
  Log(Format('FrameShelf uninstall file preflight failed (%d): %s', [ErrorCode, Path]));
  if (ErrorCode = 32) or (ErrorCode = 33) then
    Result := CustomMessage('UninstallFileBusy')
  else
    Result := CustomMessage('UninstallFileAccess');
  Result := Result + #13#10#13#10 + Path + #13#10 + SysErrorMessage(ErrorCode);
end;

function CheckPreviousUninstaller(const Target: String): String;
var
  Key, Uninstaller: String;
begin
  Result := '';
  { The Windows uninstall key survives even if rollback removed our Inno key.
    Use the registered filename, including custom paths and numbered suffixes. }
  Key := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' +
    ExpandConstant('{#SetupSetting("AppId")}') + '_is1';
  if not RegQueryStringValue(HKCU, Key, 'UninstallString', Uninstaller) then
    Exit;
  Uninstaller := RemoveQuotes(Uninstaller);
  if CompareText(AddBackslash(ExtractFileDir(Uninstaller)), Target) <> 0 then
    Exit;
  Result := CheckUninstallFile(Uninstaller, True);
  if Result = '' then
    Result := CheckUninstallFile(ChangeFileExt(Uninstaller, '.dat'), False);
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
    Result := CustomMessage('ExistingDirectory')
  else
    Result := CheckPreviousUninstaller(Target);
end;
