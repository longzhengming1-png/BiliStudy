@echo off
title BiliStudy first run
setlocal
set "DIR=%~dp0"
cd /d "%DIR%"

echo.
echo  ================================================
echo    BiliStudy - first run (no admin required)
echo  ================================================
echo.
echo    1. Unblock downloaded files
echo    2. Create desktop shortcut (BiliStudy.lnk)
echo    3. Start BiliStudy
echo.
echo    Next time just double-click the BiliStudy icon on your desktop.
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%DIR%' -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue"

if not exist "%DIR%BiliStudy.vbs" (
  echo   [ERROR] BiliStudy.vbs not found. Please extract the whole zip into one folder first.
  pause
  exit /b 1
)

start "" wscript.exe "%DIR%BiliStudy.vbs"

echo    Started. This window closes in 3 seconds.
timeout /t 3 >nul
