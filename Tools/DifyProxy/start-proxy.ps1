param(
  [switch]$Mock
)
# 启动本地 Dify 代理。凭据放在同目录 .env.local（已被 .gitignore 忽略），不会被打印。
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $here

$conn = Get-NetTCPConnection -LocalPort 5199 -State Listen -ErrorAction SilentlyContinue
if ($conn) {
  $conn.OwningProcess | ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }
  Start-Sleep -Seconds 1
  Write-Host "已停止旧代理实例"
}

if ($Mock) { $env:MOCK_UPSTREAM = '1' }
Write-Host "启动代理... (Ctrl+C 停止)"
node server.js
