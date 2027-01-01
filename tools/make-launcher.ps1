$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$appDir = Join-Path $root '发布版'
$dll = Join-Path $appDir 'BiliStudy.dll'
$ico = Join-Path $appDir 'app.ico'

$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { throw '找不到 dotnet.exe（需要 .NET 8 桌面运行时）' }
if (-not (Test-Path $dll)) { throw "找不到 $dll（先运行 build-and-sign.ps1）" }

$ws = New-Object -ComObject WScript.Shell
$lnkPath = Join-Path ([Environment]::GetFolderPath('Desktop')) 'BiliStudy.lnk'
$lnk = $ws.CreateShortcut($lnkPath)
$lnk.TargetPath = $dotnet
$lnk.Arguments = '"' + $dll + '"'
$lnk.WorkingDirectory = $appDir
$lnk.WindowStyle = 7
$lnk.Description = '只搜索与播放的 B站'
if (Test-Path $ico) { $lnk.IconLocation = $ico + ',0' }
$lnk.Save()
Write-Output ('OK: ' + $lnkPath)
Write-Output ('  -> ' + $dotnet + ' "' + $dll + '"')
