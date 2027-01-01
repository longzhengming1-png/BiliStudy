@echo off
title BiliStudy 首次启动
setlocal
set "DIR=%~dp0"
cd /d "%DIR%"

echo.
echo  ================================================
echo    BiliStudy 首次启动（不需要管理员权限）
echo  ================================================
echo.
echo   1. 去掉程序文件上的「来自网络」标记
echo   2. 在桌面创建 BiliStudy 快捷方式（指向 dotnet.exe）
echo   3. 启动程序
echo.
echo   以后直接双击桌面的 BiliStudy 图标即可。
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%DIR%' -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue"

if not exist "%DIR%启动 BiliStudy.vbs" (
  echo   找不到 启动 BiliStudy.vbs，请确认整个压缩包已完整解压到同一个文件夹。
  pause
  exit /b 1
)

start "" wscript.exe "%DIR%启动 BiliStudy.vbs"

echo   已启动。本窗口 3 秒后关闭。
timeout /t 3 >nul
