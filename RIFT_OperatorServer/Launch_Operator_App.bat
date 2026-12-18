@echo off
title RIFT: ROBOT INVASION - Operator Desktop App
cd /d "%~dp0"

netstat -ano | findstr ":8080 " | findstr "LISTENING" >nul 2>&1
if errorlevel 1 (
  echo Starting RIFT Operator Command Server in background...
  start "RIFT Operator Server" /min cmd /c "node server.js"
  timeout /t 2 /nobreak >nul
)

set "APP_URL=http://localhost:8080"

if exist "%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe" (
  start "" "%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe" --app=%APP_URL% --window-size=1440,900
  exit /b 0
)
if exist "%ProgramFiles%\Microsoft\Edge\Application\msedge.exe" (
  start "" "%ProgramFiles%\Microsoft\Edge\Application\msedge.exe" --app=%APP_URL% --window-size=1440,900
  exit /b 0
)
if exist "%ProgramFiles%\Google\Chrome\Application\chrome.exe" (
  start "" "%ProgramFiles%\Google\Chrome\Application\chrome.exe" --app=%APP_URL% --window-size=1440,900
  exit /b 0
)

start "" %APP_URL%
exit /b 0
