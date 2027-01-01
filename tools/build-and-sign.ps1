<#
  BiliStudy 发布脚本：编译 → 发布 → 签名 → 生成外置规则
  用法：
    powershell -ExecutionPolicy Bypass -File tools\build-and-sign.ps1
    加 -SelfContained 生成 66MB 免运行时单文件版
#>
param([switch]$SelfContained, [switch]$TrustCert)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tooling = Join-Path $root '.tooling'
$dist = Join-Path $root ($(if ($SelfContained) { '发布版-完整' } else { '发布版' }))

$env:PATH = (Join-Path $tooling 'dotnet') + ';' + $env:PATH
$env:DOTNET_CLI_HOME = Join-Path $tooling 'clihome'
$env:NUGET_PACKAGES = Join-Path $tooling 'nuget'
$env:APPDATA = Join-Path $tooling 'appdata'
$env:LOCALAPPDATA = Join-Path $tooling 'appdata\Local'
$env:TMP = Join-Path $tooling 'tmp'
$env:TEMP = Join-Path $tooling 'tmp'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

Write-Host ('[1/4] 清理 ' + $dist) -ForegroundColor Cyan
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Path $dist | Out-Null

Write-Host '[2/4] 发布' -ForegroundColor Cyan
Push-Location (Join-Path $root 'src\BiliStudy')
try {
    if ($SelfContained) {
        & dotnet publish -c Release -o $dist -p:SelfContained=true -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -v q --nologo
    } else {
        & dotnet publish -c Release -o $dist --no-self-contained -p:PublishSingleFile=false -v q --nologo
    }
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败（exit $LASTEXITCODE）" }
} finally { Pop-Location }

Write-Host '[3/4] 签名（可选）' -ForegroundColor Cyan
$cert = Get-ChildItem 'Cert:\CurrentUser\My' |
        Where-Object { $_.Subject -like '*BiliStudy Personal Code Signing*' } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
    Write-Host '      未找到证书，保持未签名（推荐：未签名 + 无网络标记即可静默运行）' -ForegroundColor DarkGray
} elseif (-not $TrustCert) {
    Write-Host '      未受信任的自签证书会显示"无效签名"，比不签名更糟，跳过。' -ForegroundColor DarkGray
    Write-Host '      如需签名：先跑 tools\trust-signing-cert.ps1 装信任，再加 -TrustCert' -ForegroundColor DarkGray
} else {
    $exe = Join-Path $dist 'BiliStudy.exe'
    $r = Set-AuthenticodeSignature -FilePath $exe -Certificate $cert -HashAlgorithm SHA256
    Write-Host ('      签名：' + $r.Status) -ForegroundColor $(if ($r.Status -eq 'Valid') { 'Green' } else { 'Yellow' })
}

Write-Host '[4/4] 附带文件' -ForegroundColor Cyan
# 发布版走「dotnet.exe 宿主 + 启动器 vbs」的免 SmartScreen 启动方式：
#   - 不要 apphost 的 BiliStudy.exe（它带「来自网络」标记时会被 SmartScreen 拦）
#   - 保留启动器 vbs 与图标，桌面快捷方式由 tools\make-launcher.ps1 指向 wscript.exe
Remove-Item (Join-Path $dist 'BiliStudy.exe') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $dist 'BiliStudy.pdb') -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root 'src\BiliStudy\assets\rules.default.json') (Join-Path $dist 'rules.json') -Force
Copy-Item (Join-Path $root 'src\BiliStudy\app.ico') (Join-Path $dist 'app.ico') -Force
Copy-Item (Join-Path $root 'tools\launcher\BiliStudy.vbs') (Join-Path $dist 'BiliStudy.vbs') -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root 'tools\launcher\启动 BiliStudy.vbs') (Join-Path $dist '启动 BiliStudy.vbs') -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $root 'tools\launcher\首次启动.cmd') (Join-Path $dist '首次启动.cmd') -Force -ErrorAction SilentlyContinue

Write-Host ''
Write-Host ('完成：' + $dist) -ForegroundColor Green
Get-ChildItem $dist | Select-Object Name, @{N='大小';E={'{0:N0}' -f $_.Length}} | Format-Table -AutoSize
