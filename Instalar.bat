@echo off
setlocal
title SourceDump Sentinel - Instalacao
net session >nul 2>&1
if not "%errorlevel%"=="0" (
  echo A solicitar permissoes de Administrador...
  powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\Install.ps1" -PackageRoot "%~dp0."
if errorlevel 1 (
  echo.
  echo A instalacao falhou. Consulta o log indicado acima.
  pause
  exit /b 1
)
echo.
echo Instalacao concluida. O painel sera aberto no browser.
pause
