param(
    [int]$Top = 5,
    [string]$ConnectionString = "Server=localhost;Database=JobHunterDb;Integrated Security=True;TrustServerCertificate=True;"
)

$ErrorActionPreference = "Stop"

$conn = New-Object System.Data.SqlClient.SqlConnection($ConnectionString)
try {
    $conn.Open()

    function Invoke-DiagQuery {
        param([string]$Title, [string]$Sql)
        Write-Output ""
        Write-Output "==================== $Title ===================="
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = $Sql
        [void]$cmd.Parameters.AddWithValue("@Top", $Top)
        $ad = New-Object System.Data.SqlClient.SqlDataAdapter($cmd)
        $dt = New-Object System.Data.DataTable
        [void]$ad.Fill($dt)
        if ($dt.Rows.Count -eq 0) {
            Write-Output "(Sem registros)"
        } else {
            $dt | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Output
        }
    }

    Invoke-DiagQuery -Title "ULTIMAS VAGAS EM REQUER REVISAO (TOP $Top)" -Sql @"
SELECT TOP (@Top)
    Id,
    ExternalJobId,
    Platform,
    JobTitle,
    Company,
    Status,
    LEFT(ISNULL(Notes, ''), 120) AS Notes,
    CreatedAt
FROM JobApplications
WHERE Status LIKE N'Requer Revis%'
ORDER BY Id DESC
"@

    Invoke-DiagQuery -Title "ULTIMOS DIAGNOSTICOS DE IA (TOP $($Top * 2))" -Sql @"
SELECT TOP (@Top * 2)
    Id,
    JobTitle,
    Company,
    StepNumber,
    IssueDetected,
    LEFT(ISNULL(AiDiagnosis, ''), 140) AS AiDiagnosis,
    Resolved,
    CreatedAt
FROM JobDiagnostics
ORDER BY Id DESC
"@
}
finally {
    if ($conn.State -eq 'Open') { $conn.Close() }
}

Write-Output ""
Write-Output "==================== CAIXA-PRETA DE FALHAS (wwwroot/debug/failures) ===================="
$failDir = Join-Path (Get-Location) "wwwroot\debug\failures"
if (Test-Path $failDir) {
    $jsons = Get-ChildItem $failDir -Filter "*.json" | Sort-Object LastWriteTime -Descending | Select-Object -First $Top
    if ($jsons.Count -eq 0) {
        Write-Output "(Nenhum snapshot salvo ainda - eles serao gravados automaticamente na proxima falha de modal)"
    } else {
        foreach ($f in $jsons) {
            Write-Output "Arquivo: $($f.Name) | Atualizado: $($f.LastWriteTime)"
            try {
                $obj = Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
                $errCount = if ($obj.modalSnapshot.errors) { $obj.modalSnapshot.errors.Count } else { 0 }
                $invCount = if ($obj.modalSnapshot.invalidFields) { $obj.modalSnapshot.invalidFields.Count } else { 0 }
                Write-Output "   Vaga: $($obj.jobTitle) ($($obj.company)) | Etapa $($obj.step) | Motivo: $($obj.reason)"
                Write-Output "   Erros na tela: $errCount | Campos inválidos: $invCount"
                if ($invCount -gt 0) {
                    foreach ($inv in ($obj.modalSnapshot.invalidFields | Select-Object -First 5)) {
                        Write-Output "     - [idx=$($inv.idx)] <$($inv.tag)> label='$($inv.label)' val='$($inv.value)' sel='$($inv.selectedText)'"
                    }
                }
            } catch {
                Write-Output "   (Erro ao ler JSON: $($_.Exception.Message))"
            }
        }
    }
} else {
    Write-Output "(Pasta wwwroot/debug/failures ainda nao criada - sera gerada automaticamente na proxima falha)"
}

Write-Output ""
Write-Output "==================== ULTIMOS EVENTOS DE FALHA/AUTO-HEALING NO execution.log ===================="
$logPath = Join-Path (Get-Location) "wwwroot\logs\execution.log"
if (Test-Path $logPath) {
    Get-Content $logPath -Tail 200 | Select-String -Pattern "DEEPSEEK AUTO-HEALING|AI AUTO-HEALING|AI-FIRST|MEMÓRIA 0ms|CAIXA-PRETA|TIMEOUT COPILOTO|Botão de Candidatura Simplificada|Requer Revisão|\[ETAPA " | Select-Object -Last 25 | ForEach-Object { $_.Line }
} else {
    Write-Output "(execution.log não encontrado)"
}
