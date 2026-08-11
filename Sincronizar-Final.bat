@echo off
setlocal
title SourceDump Sentinel - Sincronizacao Final

fltmc >nul 2>&1
if errorlevel 1 (
  powershell.exe -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)

set "PACOTE=%TEMP%\SourceDump-Sentinel-v0.4.2-win-x64.zip"
set "DESTINO=%~dp0distribution"
set "ZIPFINAL=%~dp0SourceDump-Sentinel-v0.4.2-win-x64.zip"

if not exist "%PACOTE%" (
  echo ERRO: Pacote temporario nao encontrado:
  echo %PACOTE%
  pause
  exit /b 1
)

echo A sincronizar o painel e a distribuicao final...
if not exist "%DESTINO%" mkdir "%DESTINO%"
copy /Y "%PACOTE%" "%ZIPFINAL%" >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath '%PACOTE%' -DestinationPath '%DESTINO%' -Force"
if errorlevel 1 (
  echo ERRO: Nao foi possivel extrair a distribuicao.
  pause
  exit /b 1
)

echo.
echo SINCRONIZACAO CONCLUIDA.
echo ZIP: %ZIPFINAL%
echo Distribuicao: %DESTINO%
pause
