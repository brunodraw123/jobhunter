Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  JOBHUNTER - ASSISTENTE DE LOGIN INDEED" -ForegroundColor Yellow
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "Iniciando sessão do Indeed no Chromium para autenticação..." -ForegroundColor White

$payload = @{
    platform = "Indeed"
    mode = "Secure"
    scope = "Brazil"
    datePosted = "all"
    targetStack = "Auto"
    maxApplications = 1
} | ConvertTo-Json

try {
    $response = Invoke-RestMethod -Uri 'http://localhost:5000/api/hunt/start' -Method Post -ContentType 'application/json' -Body $payload
    Write-Host "Chromium aberto! Conclua o login ou digite o código/senha no navegador." -ForegroundColor Green
    Write-Host "Seus cookies serão salvos permanentemente em indeed_state.json." -ForegroundColor Green
    Write-Host "Acompanhe em tempo real pelo dashboard: http://localhost:5000" -ForegroundColor Cyan
} catch {
    Write-Host "Erro ao conectar na API. Verifique se o JobHunterApp está rodando em http://localhost:5000." -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Yellow
}
