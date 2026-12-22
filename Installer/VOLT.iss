; ==============================================================================
; Script do Inno Setup 6 para o VOLT Browser (Windows x64)
; Como compilar:
;   1. Gere o executável único em ..\dist\VOLT-SingleFile\VOLT.exe
;   2. Abra este arquivo no Inno Setup Compiler e clique em Compile (Ctrl+F9)
;      ou execute: ISCC.exe Installer\VOLT.iss
; ==============================================================================

#ifndef MyAppVersion
  #define MyAppVersion "0.6.7"
#endif

#ifndef SourceExe
  #define SourceExe "..\dist\VOLT-SingleFile\VOLT.exe"
#endif

#define MyAppName "VOLT"
#define MyAppFullName "VOLT Browser"
#define MyAppPublisher "VOLT"
#define MyAppURL "https://github.com/ToltalTouch/volt-browser"
#define MyAppExeName "VOLT.exe"
#define MyAppAumid "VOLT.Browser"
#define MyAppAssocKey "VOLTHTML"

[Setup]
AppId={{7B6C3E18-4D2A-4F8B-9C1E-6A5F2D8E4B91}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppFullName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppFullName}
VersionInfoDescription=Instalador do {#MyAppFullName} {#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=VOLT-{#MyAppVersion}-Setup
SetupIconFile=..\Assets\Volt.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppFullName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter={#MyAppExeName}
RestartApplications=no
ChangesAssociations=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
brazilianportuguese.RegisterBrowserTask=Registrar o VOLT nas opções de navegador padrão do Windows
english.RegisterBrowserTask=Register VOLT as a default browser option in Windows
brazilianportuguese.WebView2Downloading=Baixando Microsoft Edge WebView2 Runtime...
english.WebView2Downloading=Downloading Microsoft Edge WebView2 Runtime...
brazilianportuguese.WebView2Installing=Instalando Microsoft Edge WebView2 Runtime...
english.WebView2Installing=Installing Microsoft Edge WebView2 Runtime...
brazilianportuguese.WebView2Failed=Não foi possível instalar o Microsoft Edge WebView2 Runtime automaticamente. Instale-o manualmente pelo site da Microsoft caso o VOLT não abra.
english.WebView2Failed=Could not automatically install Microsoft Edge WebView2 Runtime. Please install it manually from Microsoft if VOLT fails to start.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "registerbrowser"; Description: "{cm:RegisterBrowserTask}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "{#MyAppExeName}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "{#MyAppAumid}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; AppUserModelID: "{#MyAppAumid}"

[Registry]
; Registro opcional do VOLT em Aplicativos Padrão do Windows (HTTP/HTTPS e .html/.htm)
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities"; Tasks: registerbrowser; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}"; ValueType: string; ValueName: ""; ValueData: "{#MyAppFullName}"; Tasks: registerbrowser; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppFullName}"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Navegador leve, rápido e consciente de recursos."; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: """{app}\{#MyAppExeName}"",0"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".htm"; ValueData: "{#MyAppAssocKey}"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".html"; ValueData: "{#MyAppAssocKey}"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities\Startmenu"; ValueType: string; ValueName: "StartMenuInternet"; ValueData: "{#MyAppName}"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "{#MyAppAssocKey}"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "{#MyAppAssocKey}"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"",0"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Clients\StartMenuInternet\{#MyAppName}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"""; Tasks: registerbrowser

Root: HKA; Subkey: "Software\Classes\{#MyAppAssocKey}"; ValueType: string; ValueName: ""; ValueData: "Documento HTML do {#MyAppName}"; Tasks: registerbrowser; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#MyAppAssocKey}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"",0"; Tasks: registerbrowser
Root: HKA; Subkey: "Software\Classes\{#MyAppAssocKey}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: registerbrowser

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  WebView2Guid = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebView2Url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';

function HasValidWebView2Version(RootKey: Integer; const SubKey: String): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(RootKey, SubKey, 'pv', Version)
    and (Version <> '')
    and (Version <> '0.0.0.0');
end;

function IsWebView2Installed(): Boolean;
begin
  Result :=
    HasValidWebView2Version(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2Guid) or
    HasValidWebView2Version(HKCU32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2Guid) or
    HasValidWebView2Version(HKLM64, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2Guid) or
    HasValidWebView2Version(HKCU64, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2Guid);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  BootstrapperPath: String;
  ResultCode: Integer;
begin
  if (CurStep = ssPostInstall) and (not IsWebView2Installed()) then
  begin
    WizardForm.StatusLabel.Caption := CustomMessage('WebView2Downloading');
    try
      BootstrapperPath := ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe');
      DownloadTemporaryFile(WebView2Url, 'MicrosoftEdgeWebview2Setup.exe', '', nil);
      WizardForm.StatusLabel.Caption := CustomMessage('WebView2Installing');
      if (not Exec(BootstrapperPath, '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, ResultCode))
         or (not IsWebView2Installed()) then
      begin
        SuppressibleMsgBox(CustomMessage('WebView2Failed'), mbInformation, MB_OK, IDOK);
      end;
    except
      SuppressibleMsgBox(CustomMessage('WebView2Failed'), mbInformation, MB_OK, IDOK);
    end;
  end;
end;
