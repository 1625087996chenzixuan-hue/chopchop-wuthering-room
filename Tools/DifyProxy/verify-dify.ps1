# 校验 Dify 代理与应用连通性。不会输出 API Key。
$base = 'http://127.0.0.1:5199'

try {
  $h = Invoke-RestMethod -Uri "$base/health" -TimeoutSec 5
} catch {
  Write-Host "代理未启动：先运行 start-proxy.ps1" -ForegroundColor Red
  exit 1
}

Write-Host "health: appType=$($h.appType)  upstream=$($h.upstream)  hasKey=$($h.hasKey)"

if (-not $h.hasKey) {
  Write-Host ""
  Write-Host "没有检测到 DIFY_API_KEY。" -ForegroundColor Yellow
  Write-Host "把下面一行写进 $PSScriptRoot\.env.local 后重新启动代理："
  Write-Host "  DIFY_API_KEY=app-你的密钥"
  exit 0
}

Write-Host ""
Write-Host "== 应用输入变量（/params）=="
try {
  $p = Invoke-RestMethod -Uri "$base/params" -TimeoutSec 15
  $p.parameters | ConvertTo-Json -Depth 8
} catch {
  Write-Host "params 调用失败: $($_.Exception.Message)" -ForegroundColor Red
}

Write-Host ""
Write-Host "== 真实 Workflow 往返（/chat）=="
$context = @{ scene_id = 'room_wuthering_bedroom_01'; observed_objects = @('desk_main'); inventory = @('item_notebook'); known_clues = @('clue_letter') } | ConvertTo-Json -Compress
$body = @{ query = '为什么这封信不敢署名？'; conversation_id = ''; user = 'prototype_player'; inputs = @{ context = $context } } | ConvertTo-Json -Compress
try {
  $sw = [System.Diagnostics.Stopwatch]::StartNew()
  $r = Invoke-RestMethod -Uri "$base/chat" -Method Post -ContentType 'application/json' -Body ([System.Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 40
  $sw.Stop()
  Write-Host "耗时: $($sw.ElapsedMilliseconds) ms"
  Write-Host "reply: $($r.reply)"
  Write-Host "actions: $($r.actions | ConvertTo-Json -Compress)"
  Write-Host "conversation_id: $($r.conversation_id)"
} catch {
  Write-Host "调用失败: $($_.Exception.Message)" -ForegroundColor Red
}
