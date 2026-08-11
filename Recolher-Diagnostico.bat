@echo off
setlocal EnableExtensions
title SourceDump Sentinel - Recolher Diagnostico
cd /d "%~dp0"

net session >nul 2>&1
if not "%errorlevel%"=="0" (
  echo A solicitar permissoes de Administrador...
  powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)

if not exist "%~dp0installer\Collect-Diagnostics.ps1" (
  echo ERRO: Falta installer\Collect-Diagnostics.ps1 nesta pasta.
  echo Extrai novamente o pacote completo antes de executar este BAT.
  pause
  exit /b 1
)

echo ========================================================
echo       SourceDump Sentinel - Diagnostico Seguro
echo ========================================================
echo.
echo Nenhum servico sera parado e nenhuma configuracao sera alterada.
echo Tokens, utilizador, nome da maquina e enderecos IP serao ocultados.
echo.

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\Collect-Diagnostics.ps1"
if errorlevel 1 (
  echo.
  echo O diagnostico terminou com erro. Consulta a mensagem acima.
  pause
  exit /b 1
)

echo.
echo Diagnostico concluido. Envia apenas o ZIP criado no Ambiente de Trabalho.
pause

