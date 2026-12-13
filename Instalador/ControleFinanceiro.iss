; =====================================================================
;  Instalador do Controle Financeiro (versao Oficial)
;  Para gerar: abra este arquivo no Inno Setup e clique em Compile (F9),
;  ou de dois cliques em Gerar-Instalador.bat. Os dois compilam o programa antes.
; =====================================================================

#define AppName "Controle Financeiro"
#define AppExe "ControleFinanceiro.exe"
;  Compila o programa (versao Oficial, com o .NET embutido) antes de montar o instalador.
;  Assim basta abrir este arquivo no Inno Setup e clicar em Compile (F9).
#ifndef JaPublicado
;  (No GitHub, o workflow compila antes e chama o ISCC com /DJaPublicado.)
#define Comando '/c if exist publicar rmdir /s /q publicar & dotnet publish "..\ControleFinanceiro.csproj" -c Oficial -r win-x64 --self-contained true -o publicar'
#define Resultado Exec(GetEnv("ComSpec"), Comando, SourcePath, 1, SW_SHOWNORMAL)
#if Resultado != 0
  #error Falhou ao compilar o programa (dotnet publish). Confira se o projeto compila no Visual Studio na configuracao Oficial.
#endif
#endif

; A versao vem do proprio .exe (campo <Version> do .csproj)
#define AppVersion GetVersionNumbersString(AddBackslash(SourcePath) + "publicar\" + AppExe)

[Setup]
; Nao mude o AppId: e por ele que o Windows reconhece atualizacoes do mesmo programa
AppId={{C28F984A-3593-4801-BF34-192A92802806}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Controle Financeiro
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Instala so para o usuario atual: nao pede senha de administrador
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Saida
; Nome fixo: cada vez que gerar, o instalador novo grava por cima do anterior
OutputBaseFilename=Instalador Controle Financeiro
SetupIconFile=..\Recursos\financeiro.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Fecha o programa sozinho se estiver aberto durante a atualizacao
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos:"

[Files]
Source: "publicar\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Desinstalar {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Abrir o {#AppName} agora"; Flags: nowait postinstall skipifsilent
; Atualizacao automatica (instalador rodado em silencio pelo proprio programa): abre o programa de novo no fim
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WizardSilent

; Os dados (%LocalAppData%\ControleFinanceiro) e os backups NAO sao apagados ao desinstalar.
