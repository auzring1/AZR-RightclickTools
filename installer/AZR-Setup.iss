; Setup program for AZR Tools (Inno Setup 6). Built by .github/workflows/release.yml and dotnet.yml:
;   ISCC.exe /DVersion=0.6.0 /DPkgDir=<folder with app, src, tools, installer> /DOutDir=<output folder> AZR-Setup.iss
; It installs the app, the module and the tools, then adds the right-click menu to the ConfigMgr console, so there is no script to run.
; Silent install: AZR-Tools-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART [/DIR="C:\path"] [/CONSOLEDIR="C:\...\AdminConsole"]

#ifndef Version
  #define Version "0.0.0"
#endif
#ifndef PkgDir
  #define PkgDir "..\pkg"
#endif
#ifndef OutDir
  #define OutDir "..\out"
#endif

[Setup]
AppId={{B5C2E7A4-3D1F-4B6A-9E0C-7A1D2F4C8E55}
AppName=AZR Tools
AppVersion={#Version}
AppVerName=AZR Tools {#Version}
AppPublisher=AZR
AppComments=Right-click tools for the Configuration Manager console
DefaultDirName={autopf}\AZR-RightClickTools
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir={#OutDir}
OutputBaseFilename=AZR-Tools-Setup-{#Version}
LicenseFile={#PkgDir}\LICENSE
SetupIconFile=..\dotnet\src\AZR.Desktop\Assets\AZR.ico
UninstallDisplayIcon={app}\App\AZR.exe
UninstallDisplayName=AZR Tools
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "consolenode"; Description: "Add an AZR Tools node (welcome page) to Assets and Compliance in the console (experimental)"; Flags: unchecked

[Files]
Source: "{#PkgDir}\app\*"; DestDir: "{app}\App"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PkgDir}\src\AZR.RightClickTools\*"; DestDir: "{app}\Module\AZR.RightClickTools"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PkgDir}\src\Launcher\Invoke-AZRLauncher.ps1"; DestDir: "{app}\Launcher"; Flags: ignoreversion
Source: "{#PkgDir}\src\Actions.psd1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PkgDir}\src\Nodes.psd1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PkgDir}\tools\*"; DestDir: "{app}\tools"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PkgDir}\installer\Register-AZRMenu.ps1"; DestDir: "{app}\installer"; Flags: ignoreversion
Source: "{#PkgDir}\installer\Unregister-AZRMenu.ps1"; DestDir: "{app}\installer"; Flags: ignoreversion
Source: "{#PkgDir}\installer\ConsoleNode\*.cs"; DestDir: "{app}\installer\ConsoleNode"; Flags: ignoreversion
Source: "{#PkgDir}\icons\*.png"; DestDir: "{app}\icons"; Flags: ignoreversion
Source: "{#PkgDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PkgDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{commonprograms}\AZR Tools\AZR Tools"; Filename: "{app}\App\AZR.exe"; Comment: "AZR Tools dashboards and right-click tools"
Name: "{commonprograms}\AZR Tools\README"; Filename: "{app}\README.md"

[UninstallDelete]
Type: files; Name: "{app}\console-dir.txt"
Type: files; Name: "{app}\install-menu.log"
Type: dirifempty; Name: "{app}"

[Code]
var
  ConsolePage: TInputDirWizardPage;
  ConsoleDir: String;
  RegistrationNote: String;

// The console folder from the SMS_ADMIN_UI_PATH variable the console sets: ...\AdminConsole\bin (or ...\bin\i386 on older consoles).
function DetectConsoleDir(): String;
var
  Bin: String;
begin
  Result := '';
  Bin := GetEnv('SMS_ADMIN_UI_PATH');
  if Bin = '' then Exit;
  Bin := RemoveBackslashUnlessRoot(Bin);
  if CompareText(ExtractFileName(Bin), 'i386') = 0 then Bin := ExtractFileDir(Bin);
  Result := ExtractFileDir(Bin);
end;

function PowerShellExe(): String;
begin
  Result := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
end;

procedure InitializeWizard;
begin
  ConsoleDir := ExpandConstant('{param:CONSOLEDIR|}');
  if ConsoleDir = '' then ConsoleDir := DetectConsoleDir();
  ConsolePage := CreateInputDirPage(wpSelectDir, 'ConfigMgr console',
    'Where is the Configuration Manager console installed?',
    'AZR Tools adds its right-click menu to this console (the folder is usually named AdminConsole). Leave the box empty to install without the menu.',
    False, '');
  ConsolePage.Add('');
  ConsolePage.Values[0] := ConsoleDir;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = ConsolePage.ID then
  begin
    ConsoleDir := Trim(ConsolePage.Values[0]);
    if ConsoleDir <> '' then
    begin
      if not DirExists(ConsoleDir) then
      begin
        MsgBox('That folder does not exist. Pick the console folder, or leave the box empty to install without the menu.', mbError, MB_OK);
        Result := False;
      end
      else if not DirExists(AddBackslash(ConsoleDir) + 'XmlStorage') then
        Result := MsgBox('That folder has no XmlStorage folder, so it does not look like the ConfigMgr console folder. Use it anyway?', mbConfirmation, MB_YESNO) = IDYES;
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  Args, Log: String;
begin
  if CurStep <> ssPostInstall then Exit;
  ConsoleDir := Trim(ConsoleDir);
  if ConsoleDir = '' then
  begin
    RegistrationNote := 'No ConfigMgr console was selected, so the right-click menu was not added. Run this setup again on a computer that has the console.';
    Exit;
  end;
  ConsoleDir := RemoveBackslashUnlessRoot(ConsoleDir);
  Log := ExpandConstant('{app}\install-menu.log');
  SaveStringToFile(ExpandConstant('{app}\console-dir.txt'), ConsoleDir, False);
  Args := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\installer\Register-AZRMenu.ps1') +
    '" -InstallDir "' + ExpandConstant('{app}') + '" -ConsoleDir "' + ConsoleDir + '" -LogPath "' + Log + '"';
  if WizardIsTaskSelected('consolenode') then Args := Args + ' -WithNode';
  if Exec(PowerShellExe(), Args, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0) then
    RegistrationNote := 'The right-click menu was added to the console. Close and reopen the ConfigMgr console, then right-click a device or collection and open AZR Tools.'
  else
  begin
    RegistrationNote := 'The program was installed, but the right-click menu could not be added. The reason is in ' + Log + '.';
    if not WizardSilent then
      MsgBox('The right-click menu could not be added to the ConfigMgr console.' + #13#10 + #13#10 + 'The reason is in:' + #13#10 + Log, mbError, MB_OK);
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and (RegistrationNote <> '') then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 + RegistrationNote;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Saved: AnsiString;
  Dir: String;
  ResultCode: Integer;
begin
  if CurUninstallStep <> usUninstall then Exit;
  if LoadStringFromFile(ExpandConstant('{app}\console-dir.txt'), Saved) then
  begin
    Dir := Trim(String(Saved));
    if (Dir <> '') and DirExists(Dir) then
      Exec(PowerShellExe(), '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\installer\Unregister-AZRMenu.ps1') + '" -ConsoleDir "' + Dir + '"',
        '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;
