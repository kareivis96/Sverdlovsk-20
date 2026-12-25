@echo off
chcp 65001 >nul
title Sverdlovsk-20 server
cd /d "%~dp0"
"dotnet\dotnet.exe" "app\sverdlovsk20-server.dll" --saves "%~dp0saves" %*
if errorlevel 1 pause
