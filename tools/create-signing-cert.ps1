<#
  创建本机代码签名证书（BiliStudy 专用）
  - 证书放「当前用户」证书库，不需要管理员
  - 同时导出 .cer 供安装信任使用
  只需运行一次。重装系统后重新运行即可。
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cerPath = Join-Path $root 'tools\BiliStudy-Signing.cer'

$existing = Get-ChildItem 'Cert:\CurrentUser\My' |
            Where-Object { $_.Subject -like '*BiliStudy Personal Code Signing*' } |
            Sort-Object NotAfter -Descending | Select-Object -First 1

if ($existing) {
    Write-Host ('已有证书：' + $existing.Thumbprint + '  到期 ' + $existing.NotAfter) -ForegroundColor Yellow
    $cert = $existing
} else {
    Write-Host '创建新证书…' -ForegroundColor Cyan
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject 'CN=BiliStudy Personal Code Signing' `
        -KeyUsage DigitalSignature `
        -FriendlyName 'BiliStudy Personal Code Signing' `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -NotAfter (Get-Date).AddYears(10)
    Write-Host ('已创建：' + $cert.Thumbprint) -ForegroundColor Green
}

Export-Certificate -Cert $cert -FilePath $cerPath -Force | Out-Null
Write-Host ('公钥已导出：' + $cerPath) -ForegroundColor Green
Write-Host ''
Write-Host '下一步：运行 tools\trust-signing-cert.ps1（会请求一次管理员权限）' -ForegroundColor Yellow
