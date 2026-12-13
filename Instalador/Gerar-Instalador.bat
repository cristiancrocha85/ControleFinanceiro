@echo off
setlocal
rem =====================================================================
rem  Gera o instalador da versao OFICIAL do Controle Financeiro.
rem  O proprio ControleFinanceiro.iss compila o programa (Oficial, com o .NET embutido)
rem  e depois monta o instalador. Este .bat so chama o Inno Setup sem abrir a tela dele.
rem  Resultado: Instalador\Saida\Instalador Controle Financeiro.exe (grava por cima do anterior)
rem =====================================================================
cd /d "%~dp0"

echo.
rem Procura o Inno Setup 7 (64 ou 32 bits) e, se nao achar, o 6
set "ISCC="
for %%V in (6 7) do (
    if exist "%LocalAppData%\Programs\Inno Setup %%V\ISCC.exe" set "ISCC=%LocalAppData%\Programs\Inno Setup %%V\ISCC.exe"
    if exist "%ProgramFiles(x86)%\Inno Setup %%V\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup %%V\ISCC.exe"
    if exist "%ProgramFiles%\Inno Setup %%V\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup %%V\ISCC.exe"
)
if not defined ISCC for /f "delims=" %%I in ('where ISCC.exe 2^>nul') do if not defined ISCC set "ISCC=%%I"
if not defined ISCC (
    echo.
    echo Inno Setup nao encontrado. Baixe e instale em https://jrsoftware.org/isdl.php
    echo e rode este arquivo de novo.
    pause
    exit /b 1
)

echo.
echo Compilando o programa e montando o instalador com "%ISCC%"...
"%ISCC%" ControleFinanceiro.iss
if errorlevel 1 (
    echo.
    echo ERRO ao montar o instalador.
    pause
    exit /b 1
)

echo.
echo Pronto! O instalador esta em: %~dp0Saida
explorer "%~dp0Saida"
pause
