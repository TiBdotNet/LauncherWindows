; Installeur Windows de LauncherWindows (Inno Setup 6.3 ou plus récent)
;
; Compilation (après dotnet publish, voir installer\build.ps1) :
;   iscc /DAppVersion=1.0.0 /DArch=x64 /DPublishDir=..\publish\win-x64 installer\LauncherWindows.iss
;
; Arch : x64, arm64 ou x86. Le setup est écrit dans OutputDir (dist\ par défaut).

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
; Version numérique pour les propriétés du fichier (sans suffixe « -beta »…)
#ifndef FileVersion
  #define FileVersion AppVersion
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish\win-" + Arch
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "LauncherWindows"
#define AppExe "LauncherWindows.exe"
#define AppPublisher "ThinkInBytes"
#define AppUrl "https://github.com/TiBdotNet/LauncherWindows"

[Setup]
; Ne jamais changer AppId : il relie les mises à jour et la désinstallation.
AppId={{B3D7E2A1-5C4F-4E8B-9A6D-1F2C3E4D5A60}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#FileVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Par défaut pour l'utilisateur courant (pas d'UAC) ; une boîte de dialogue
; propose d'installer pour tous les utilisateurs (Program Files, admin).
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#elif Arch == "x86"
; Le x86 tourne aussi sur Windows 64 bits (x64 et ARM64), installé dans Program Files (x86).
ArchitecturesAllowed=x86compatible
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
; Windows 10 1809, comme l'app (TargetPlatformMinVersion)
MinVersion=10.0.17763
LicenseFile=..\LICENSE
SetupIconFile=..\src\LauncherWindows.App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir={#OutputDir}
OutputBaseFilename={#AppName}-{#AppVersion}-{#Arch}-setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; Le dock tourne en permanence : le fermer pour remplacer ses fichiers, puis le relancer.
CloseApplications=yes
RestartApplications=no

[Languages]
; Les noms sont les codes de langue de l'app (en-US / fr-FR), voir AppLang().
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[CustomMessages]
StartWithWindows=Start {#AppName} with Windows
fr.StartWithWindows=Démarrer {#AppName} avec Windows

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "{cm:StartWithWindows}"; Flags: unchecked

[Files]
; Publication autonome en dossier : runtime .NET et Windows App SDK inclus.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
; Même raccourci que l'option « Démarrer avec Windows » de l'app, qui reste maître ensuite.
Name: "{userstartup}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: startup

[Registry]
; HKA = HKCU pour une installation utilisateur, HKLM pour tous les utilisateurs.
; Langue choisie dans l'installeur : l'app la propose au premier lancement.
Root: HKA; Subkey: "Software\{#AppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\{#AppName}"; ValueType: string; ValueName: "Language"; ValueData: "{code:AppLang}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Fermer le dock, puis réafficher les icônes du bureau s'il les avait masquées.
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im {#AppExe}"; Flags: runhidden; RunOnceId: "StopDock"
Filename: "{app}\{#AppExe}"; Parameters: "--restore-desktop-icons"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreDesktopIcons"

[UninstallDelete]
; Raccourci créé par l'option « Démarrer avec Windows » de l'app
Type: files; Name: "{userstartup}\{#AppName}.lnk"
; Catalogue, réglages et journaux de l'app
Type: filesandordirs; Name: "{userappdata}\{#AppName}"

[Code]
function AppLang(Param: String): String;
begin
  if ActiveLanguage = 'fr' then
    Result := 'fr-FR'
  else
    Result := 'en-US';
end;
