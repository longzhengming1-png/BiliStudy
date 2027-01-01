@echo off
rem BiliStudy 本地构建脚本（不污染系统环境，全部工具链在 .tooling 内）
setlocal
set "ROOT=%~dp0.."
set "ROOT=%ROOT%\.."
for %%i in ("%~dp0..\..") do set "ROOT=%%~fi"
set "TOOLING=%ROOT%\.tooling"

set "PATH=%TOOLING%\dotnet;%PATH%"
set "DOTNET_CLI_HOME=%TOOLING%\clihome"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "NUGET_PACKAGES=%TOOLING%\nuget"
set "APPDATA=%TOOLING%\appdata"
set "LOCALAPPDATA=%TOOLING%\appdata\Local"
set "TMP=%TOOLING%\tmp"
set "TEMP=%TOOLING%\tmp"
set "MSBUILDDISABLENODEREUSE=1"

if not exist "%APPDATA%" mkdir "%APPDATA%"
if not exist "%LOCALAPPDATA%" mkdir "%LOCALAPPDATA%"
if not exist "%TMP%" mkdir "%TMP%"

echo [build] configuration=%1
dotnet build "%~dp0BiliStudy.csproj" -c %1 -v m %2
exit /b %ERRORLEVEL%
