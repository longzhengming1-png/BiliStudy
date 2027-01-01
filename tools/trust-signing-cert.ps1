<#
  把 BiliStudy 的签名证书装进本机信任存储。
  做完之后 Windows 会认为这个程序「发布者已知」，SmartScreen 不再拦。
  需要一次管理员权限（会弹 UAC），之后永久有效。

  装两处：
    LocalMachine\Root             —— 让签名链可信
    LocalMachine\TrustedPublisher —— 让 Windows 把它当「可信发布者」
#>
$ErrorActionPreference = 'Stop'

# 自提权
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host '需要管理员权限，正在重新启动…' -ForegroundColor Yellow
    $argList = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"'
    Start-Process powershell -Verb RunAs -ArgumentList $argList
    exit
}

$root = Split-Path -Parent $PSScriptRoot
$cer = Join-Path $root 'tools\BiliStudy-Signing.cer'
if (-not (Test-Path $cer)) { throw "找不到证书文件：$cer（先运行 create-signing-cert.ps1）" }

$cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $cer
Write-Host ('证书：' + $cert.Subject) -ForegroundColor Cyan

foreach ($storeName in @('Root', 'TrustedPublisher')) {
    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store($storeName, 'LocalMachine')
    $store.Open('ReadWrite')
    try {
        # 已存在就不重复加
        $exists = $store.Certificates | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }
        if ($exists) {
            Write-Host ("  LocalMachine\$storeName ：已存在") -ForegroundColor DarkGray
        } else {
            $store.Add($cert)
            Write-Host ("  LocalMachine\$storeName ：已添加") -ForegroundColor Green
        }
    } finally { $store.Close() }
}

Write-Host ''
Write-Host '完成。之后运行 BiliStudy.exe 不会再被 SmartScreen 当「未知发布者」拦。' -ForegroundColor Green
Write-Host '按任意键关闭…'
$null = $Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown')
