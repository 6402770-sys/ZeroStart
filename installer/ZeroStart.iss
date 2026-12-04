; Instalador de ZeroStart (Inno Setup 6). Se compila con installer\build.ps1, que pasa AppVersion, PublishDir y OutputDir.
; Instala por usuario (sin admin) en %LOCALAPPDATA%\Programs\ZeroStart, con acceso en el menú Inicio y entrada en
; Configuración → Aplicaciones. El ayudante para apps de administrador (Program Files) lo maneja la propia app:
; el instalador lo actualiza y el desinstalador lo quita, pidiendo UAC solo si está instalado.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{FF1F09A2-BD6F-43C9-8FBB-79B7189079AC}
AppName=ZeroStart
AppVersion={#AppVersion}
AppVerName=ZeroStart {#AppVersion}
AppPublisher=6402770-sys
AppPublisherURL=https://github.com/6402770-sys/ZeroStart
AppSupportURL=https://github.com/6402770-sys/ZeroStart/issues
AppUpdatesURL=https://github.com/6402770-sys/ZeroStart/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\ZeroStart
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 11 23H2
MinVersion=10.0.22631
OutputDir={#OutputDir}
OutputBaseFilename=ZeroStart-Setup-{#AppVersion}
SetupIconFile=..\src\ZeroStart.App\Assets\zerostart.ico
UninstallDisplayIcon={app}\ZeroStart.exe
UninstallDisplayName=ZeroStart
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage

[Languages]
; El primero es el que se usa si Windows no está en español ni en inglés (igual que la app).
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
en.LaunchApp=Open ZeroStart
es.LaunchApp=Abrir ZeroStart
en.UpdatingHelper=Updating the administrator apps helper...
es.UpdatingHelper=Actualizando el ayudante para apps de administrador...
en.HelperLeft=The helper for administrator apps could not be removed (permission was cancelled).%n%nTo remove it manually, run as administrator:%nschtasks /Delete /TN "\ZeroStart\ElevatedHook" /F%nand delete C:\Program Files\ZeroStart.
es.HelperLeft=No se pudo quitar el ayudante para apps de administrador (se canceló el permiso).%n%nPara quitarlo a mano, como administrador:%nschtasks /Delete /TN "\ZeroStart\ElevatedHook" /F%ny borrá C:\Program Files\ZeroStart.
en.DeleteData=Also delete your ZeroStart data (settings, pins, clipboard history, snippets and file index)?
es.DeleteData=¿Borrar también tus datos de ZeroStart (configuración, anclados, historial del portapapeles, snippets e índice de archivos)?

[Files]
; El exe publicado se llama ZeroStart.App.exe; se instala como ZeroStart.exe. Las DLL nativas van al lado (no se extraen a %TEMP%).
Source: "{#PublishDir}\ZeroStart.App.exe"; DestDir: "{app}"; DestName: "ZeroStart.exe"; Flags: ignoreversion
Source: "{#PublishDir}\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\ZeroStart"; Filename: "{app}\ZeroStart.exe"

[Run]
; No hace nada (ni pide UAC) si el ayudante no está instalado o ya es de este build.
Filename: "{app}\ZeroStart.exe"; Parameters: "--update-elevated-hook"; StatusMsg: "{cm:UpdatingHelper}"; Flags: waituntilterminated
Filename: "{app}\ZeroStart.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ Cierra de forma ordenada la instancia que corre (ZeroStart.exe --quit espera a que termine). }
procedure QuitApp(const Exe: String);
var
  Code: Integer;
begin
  if FileExists(Exe) then
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  QuitApp(ExpandConstant('{app}\ZeroStart.exe'));
  { Copias sueltas (por ejemplo la del zip en Descargas) o versiones sin --quit: se cierran a la fuerza.
    Solo alcanza a procesos de este usuario sin elevar; el ayudante elevado sale solo al cerrarse ZeroStart. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ZeroStart.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

{ Si "Iniciar con Windows" estaba activo (quizá apuntando a una copia suelta vieja), pasa a apuntar a la instalada.
  La app también lo sincroniza al arrancar, pero así no queda la copia vieja arrancando con Windows. }
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and RegValueExists(HKEY_CURRENT_USER, RunKey, 'ZeroStart') then
    RegWriteStringValue(HKEY_CURRENT_USER, RunKey, 'ZeroStart', '"' + ExpandConstant('{app}\ZeroStart.exe') + '" --background');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Exe: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exe := ExpandConstant('{app}\ZeroStart.exe');
    QuitApp(Exe);
    if FileExists(Exe) then
    begin
      { Pide UAC solo si el ayudante está instalado. }
      if Exec(Exe, '--remove-elevated-hook', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code <> 0) and not UninstallSilent then
        MsgBox(CustomMessage('HelperLeft'), mbInformation, MB_OK);
    end;
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'ZeroStart');
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    if not UninstallSilent then
      if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(ExpandConstant('{localappdata}\ZeroStart'), True, True, True);
  end;
end;
