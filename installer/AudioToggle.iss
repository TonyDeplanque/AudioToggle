; Installateur d'AudioToggle (Inno Setup 6 : https://jrsoftware.org/isinfo.php)
;
; Compilé par release.cmd. La version est lue dans AudioToggle.exe
; (AssemblyVersion de AudioToggle.cs) : il n'y a qu'un seul endroit à modifier.
;
; Installe pour l'utilisateur courant uniquement, sans droits administrateur :
;   %LOCALAPPDATA%\Programs\AudioToggle\AudioToggle.exe
;   raccourci dans le menu Démarrer, lancement au démarrage de Windows en option,
;   désinstallation depuis Paramètres > Applications.

#define AppName "AudioToggle"
#define AppExe "AudioToggle.exe"
#define AppId "4F35C76B-7E96-4CB2-AAE8-E170960F0ADC"
#define RepoUrl "https://github.com/TonyDeplanque/AudioToggle"
#define ExeFile SourcePath + "..\" + AppExe

#ifndef AppVersion
  #define VerMajor
  #define VerMinor
  #define VerRev
  #define VerBuild
  #expr GetVersionComponents(ExeFile, VerMajor, VerMinor, VerRev, VerBuild)
  #define AppVersion Str(VerMajor) + "." + Str(VerMinor) + "." + Str(VerRev)
#endif

[Setup]
AppId={{{#AppId}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=TonyDeplanque
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}
AppUpdatesURL={#RepoUrl}/releases
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Installation d'{#AppName}

PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=no
UsePreviousAppDir=no

OutputDir=..\dist
OutputBaseFilename={#AppName}-Setup-{#AppVersion}
SetupIconFile=..\AudioToggle.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
WizardSizePercent=100
Compression=lzma2
SolidCompression=yes
ShowLanguageDialog=no
; AudioToggle est fermé proprement par le code plus bas (commande --quit)
CloseApplications=no
RestartApplications=no

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
; Proposé seulement à la première installation : ensuite, c'est le menu d'AudioToggle qui décide
Name: "autostart"; Description: "Lancer AudioToggle au démarrage de Windows"; Check: not IsUpgrade

[Files]
Source: "..\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Bascule entre haut-parleurs et casque"

[Run]
Filename: "{app}\{#AppExe}"; Description: "Lancer AudioToggle maintenant"; Flags: nowait postinstall

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'AudioToggle';
  AppMutexName = 'Local\AudioToggle.SingleInstance';

var
  Upgrade: Boolean;

function IsUpgrade: Boolean;
begin
  Result := Upgrade;
end;

function InitializeSetup: Boolean;
begin
  Upgrade := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#AppId}}_is1');
  Result := True;
end;

{ Demande à AudioToggle de se fermer (s'il tourne) en lançant Exe --quit, puis attend 5 s maximum. }
procedure StopAudioToggle(Exe: String);
var
  Code, I: Integer;
begin
  if not CheckForMutexes(AppMutexName) then Exit;
  if FileExists(Exe) then
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 50 do
  begin
    if not CheckForMutexes(AppMutexName) then Exit;
    Sleep(100);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes(AppMutexName) then
  begin
    { On utilise le nouvel exe : il sait toujours envoyer --quit, où que soit l'ancien. }
    ExtractTemporaryFile('{#AppExe}');
    StopAudioToggle(ExpandConstant('{tmp}\{#AppExe}'));
  end;
  if CheckForMutexes(AppMutexName) then
    Result := 'AudioToggle est encore ouvert. Fermez-le (clic droit sur son icône, puis Quitter) et relancez l''installation.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Cmd: String;
begin
  if CurStep <> ssPostInstall then Exit;
  Cmd := '"' + ExpandConstant('{app}\{#AppExe}') + '"';
  if not Upgrade then
  begin
    if WizardIsTaskSelected('autostart') then
      RegWriteStringValue(HKCU, RunKey, RunValue, Cmd)
    else
      RegDeleteValue(HKCU, RunKey, RunValue);
  end
  else if RegValueExists(HKCU, RunKey, RunValue) then
    { Mise à jour : on garde le choix de l'utilisateur, en remettant le bon chemin au cas où }
    RegWriteStringValue(HKCU, RunKey, RunValue, Cmd);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopAudioToggle(ExpandConstant('{app}\{#AppExe}'));
    RegDeleteValue(HKCU, RunKey, RunValue);
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    if DirExists(ExpandConstant('{userappdata}\AudioToggle')) then
      if SuppressibleMsgBox('Supprimer aussi les réglages d''AudioToggle (choix des périphériques, jeton GitHub) ?',
           mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
        DelTree(ExpandConstant('{userappdata}\AudioToggle'), True, True, True);
  end;
end;
