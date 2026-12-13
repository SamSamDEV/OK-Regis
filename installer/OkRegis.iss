; Installateur d'OK Régis (Inno Setup 6).
; Construit par installer\build-installer.ps1, qui prépare le dossier "staging" (appli + modèles vocaux FR/EN/ES).
;
; Installe pour l'utilisateur courant : aucun droit administrateur nécessaire.

#ifndef AppVersion
  #define AppVersion "1.0.4"
#endif
#define AppName "OK Régis"
#define AppExe "OkRegis.App.exe"

[Setup]
AppId={{6F1C4C58-3B0E-4D7B-9F2A-0B1D5E7A9C42}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=SamSamDEV
AppPublisherURL=https://github.com/SamSamDEV/OK-Regis
AppSupportURL=https://github.com/SamSamDEV/OK-Regis/issues
DefaultDirName={autopf}\OK Regis
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Output
OutputBaseFilename=OKRegis-Setup-{#AppVersion}
SetupIconFile=..\src\OkRegis.App\Assets\okregis.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\LICENSE
; ferme l'appli si elle tourne pendant l'installation / la mise à jour
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; l'appli (autonome : aucun .NET à installer)
Source: "staging\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; les modèles vocaux des trois langues : rien à télécharger au premier lancement
Source: "staging\models\*"; DestDir: "{app}\models"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// À la désinstallation, on retire le démarrage automatique créé par l'appli, MAIS seulement s'il pointe vers la copie
// qu'on désinstalle : une autre copie d'OK Régis (par exemple un dossier de développement) garde le sien.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'OK-Regis', Value) then
      if CompareText(Value, '"' + ExpandConstant('{app}\{#AppExe}') + '"') = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'OK-Regis');
  end;
end;
