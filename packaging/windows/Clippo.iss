#if VER < EncodeVer(6, 7, 4)
  #error Inno Setup 6.7.4 or newer is required to build Clippo.
#endif

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef BinaryDirectory
  #define BinaryDirectory AddBackslash(SourcePath) + "..\..\build\windows\app"
#endif
#ifndef AppIdOverride
  #define AppIdOverride "{{85D8D344-6D20-4FE8-8D9A-EF23184560A4}"
#endif
#ifndef InstallNameOverride
  #define InstallNameOverride "Clippo"
#endif
#ifndef StartupValueNameOverride
  #define StartupValueNameOverride "Clippo"
#endif
#ifndef StartupArgumentsOverride
  #define StartupArgumentsOverride "--startup"
#endif
#ifndef ShortcutArgumentsOverride
  #define ShortcutArgumentsOverride ""
#endif
#ifndef OutputBaseName
  #define OutputBaseName "Clippo-v" + AppVersion + "-setup"
#endif
#define AppIconPath AddBackslash(SourcePath) + "..\..\src\Clippo.Windows\Assets\Clippo.ico"

[Setup]
AppId={#AppIdOverride}
AppName={#InstallNameOverride}
AppVersion={#AppVersion}
AppVerName={#InstallNameOverride} {#AppVersion}
AppPublisher=Clippo contributors
DefaultDirName={localappdata}\Programs\{#InstallNameOverride}
DefaultGroupName={#InstallNameOverride}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableDirPage=no
DisableProgramGroupPage=yes
DisableWelcomePage=no
AllowNoIcons=yes
LicenseFile=..\..\LICENSE
WizardStyle=modern dynamic
#if FileExists(AppIconPath)
SetupIconFile={#AppIconPath}
#endif
UninstallDisplayIcon={app}\Clippo.exe
UninstallDisplayName={#InstallNameOverride}
OutputDir=..\..\dist\windows
OutputBaseFilename={#OutputBaseName}
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=Clippo
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription=Instalador de Clippo
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=Clippo.exe
RestartApplications=no
SetupMutex=Local\{#StartupValueNameOverride}.Setup
Uninstallable=yes
CreateUninstallRegKey=yes
UsePreviousTasks=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
spanish.DesktopTask=Crear un acceso directo en el escritorio
spanish.InstallOptions=Opciones de instalación:
spanish.StartupTask=Iniciar Clippo al entrar en Windows
spanish.LaunchClippo=Ejecutar Clippo en la bandeja del sistema
spanish.CloseError=No se pudo cerrar Clippo. Sal de Clippo desde su icono de la bandeja y vuelve a intentarlo.
spanish.StartupError=No se pudo guardar el inicio automático de Clippo. Puedes activarlo después desde Ajustes.
spanish.FinishedInfo=Clippo está listo.%n%nSe ejecuta en la bandeja del sistema. Win + V abre tu historial mejorado mientras Clippo está activo.%n%nTu historial y tus ajustes se conservarán al desinstalar.
english.DesktopTask=Create a desktop shortcut
english.InstallOptions=Installation options:
english.StartupTask=Start Clippo when signing in to Windows
english.LaunchClippo=Run Clippo in the system tray
english.CloseError=Clippo could not be closed. Exit Clippo using its system tray icon, then try again.
english.StartupError=Clippo could not save its startup setting. You can enable it later in Settings.
english.FinishedInfo=Clippo is ready.%n%nIt runs in the system tray. Win + V opens your enhanced history while Clippo is running.%n%nYour history and settings will be preserved when you uninstall.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopTask}"; GroupDescription: "{cm:InstallOptions}"; Flags: unchecked
#ifdef QA_BUILD
Name: "startup"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:InstallOptions}"; Flags: unchecked
#else
Name: "startup"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:InstallOptions}"
#endif

[Files]
Source: "{#BinaryDirectory}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\CONTRIBUTING.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#InstallNameOverride}"; Filename: "{app}\Clippo.exe"; Parameters: "{#ShortcutArgumentsOverride}"; WorkingDir: "{app}"; AppUserModelID: "{#StartupValueNameOverride}.Clipboard"
Name: "{group}\Desinstalar {#InstallNameOverride}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#InstallNameOverride}"; Filename: "{app}\Clippo.exe"; Parameters: "{#ShortcutArgumentsOverride}"; WorkingDir: "{app}"; AppUserModelID: "{#StartupValueNameOverride}.Clipboard"; Tasks: desktopicon

#ifndef QA_BUILD
[Run]
Filename: "{app}\Clippo.exe"; Parameters: "--startup"; Description: "{cm:LaunchClippo}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent
#endif

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupValueName = '{#StartupValueNameOverride}';
  ApplicationMutex = 'Local\Clippo.Clipboard.v1.Instance';
  QuitEventName = 'Local\Clippo.Clipboard.v1.Quit';
  EventModifyState = $0002;

function OpenQuitEvent(DesiredAccess: LongWord; InheritHandle: Boolean; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SignalQuitEvent(EventHandle: THandle): Boolean;
  external 'SetEvent@kernel32.dll stdcall';
function CloseQuitEvent(EventHandle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function StartupCommand: String;
begin
  Result := '"' + ExpandConstant('{app}\Clippo.exe') + '" {#StartupArgumentsOverride}';
end;

procedure RemoveOwnStartup;
var
  Existing: String;
begin
  if RegQueryStringValue(HKCU, RunKey, StartupValueName, Existing) and
    (CompareText(Trim(Existing), StartupCommand) = 0) then
    RegDeleteValue(HKCU, RunKey, StartupValueName);
end;

function StopRunningClippo: Boolean;
var
  ExitCode: Integer;
  Attempt: Integer;
  EventHandle: THandle;
begin
  Result := True;
#ifndef QA_BUILD
  if not CheckForMutexes(ApplicationMutex) then
    Exit;

  if FileExists(ExpandConstant('{app}\Clippo.exe')) then
    Exec(ExpandConstant('{app}\Clippo.exe'), '--quit', ExpandConstant('{app}'),
      SW_HIDE, ewWaitUntilTerminated, ExitCode);

  if CheckForMutexes(ApplicationMutex) then
  begin
    EventHandle := OpenQuitEvent(EventModifyState, False, QuitEventName);
    if EventHandle <> 0 then
    begin
      try
        SignalQuitEvent(EventHandle);
      finally
        CloseQuitEvent(EventHandle);
      end;
    end;
  end;

  for Attempt := 1 to 50 do
  begin
    if not CheckForMutexes(ApplicationMutex) then
      Exit;
    Sleep(100);
  end;
  Result := not CheckForMutexes(ApplicationMutex);
#endif
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not StopRunningClippo then
    Result := CustomMessage('CloseError');
end;

function InitializeUninstall: Boolean;
begin
  Result := StopRunningClippo;
  if not Result then
    SuppressibleMsgBox(CustomMessage('CloseError'), mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('startup') then
    begin
      if not RegWriteStringValue(HKCU, RunKey, StartupValueName, StartupCommand) then
        SuppressibleMsgBox(CustomMessage('StartupError'), mbError, MB_OK, IDOK);
    end
    else
      RemoveOwnStartup;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RemoveOwnStartup;
end;

procedure InitializeWizard;
begin
  WizardForm.FinishedLabel.Caption := CustomMessage('FinishedInfo');
end;
