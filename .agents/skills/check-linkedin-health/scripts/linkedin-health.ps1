param(
    [string]$ConnectionString = "Server=localhost;Database=JobHunterDb;Integrated Security=True;TrustServerCertificate=True;"
)

$ErrorActionPreference = "Stop"
$driftAlerts = New-Object System.Collections.Generic.List[string]

Write-Output "===================================================================="
Write-Output "   JOBHUNTER AI - BOLETIM DE SAUDE DO LAYOUT LINKEDIN (CANARIO)"
Write-Output "===================================================================="

# 1. Sessao autenticada
Write-Output ""
Write-Output "[1/5] SESSAO LINKEDIN (linkedin_state.json)"
$statePath = Join-Path (Get-Location) "linkedin_state.json"
if (Test-Path $statePath) {
    $fi = Get-Item $statePath
    $ageDays = [math]::Round(((Get-Date) - $fi.LastWriteTime).TotalDays, 1)
    if ($ageDays -gt 14) {
        Write-Output "  [AVISO] Sessao encontrada mas tem $ageDays dias (recomendado renovar em breve)."
    } else {
        Write-Output "  [OK] Sessao ativa em disco (atualizada ha $ageDays dia(s), $($fi.Length) bytes)."
    }
} else {
    Write-Output "  [ALERTA] linkedin_state.json nao encontrado na raiz do projeto."
    $driftAlerts.Add("Sessao LinkedIn ausente")
}

# 2. SQL Server: Saude das buscas recentes + Answer Memory
Write-Output ""
Write-Output "[2/5] BUSCA DE CARDS (SQL JobSearchQueries - ultimas 5 LinkedIn)"
$conn = New-Object System.Data.SqlClient.SqlConnection($ConnectionString)
try {
    $conn.Open()

    $cmd = $conn.CreateCommand()
    $cmd.CommandText = @"
SELECT TOP 5 Id, Scope, TargetStack, ResultsFound, CreatedAt
FROM JobSearchQueries
WHERE Platform = 'LinkedIn'
ORDER BY Id DESC
"@
    $ad = New-Object System.Data.SqlClient.SqlDataAdapter($cmd)
    $dt = New-Object System.Data.DataTable
    [void]$ad.Fill($dt)

    if ($dt.Rows.Count -eq 0) {
        Write-Output "  (Nenhuma busca LinkedIn registrada ainda)"
    } else {
        $lowCount = 0
        foreach ($row in $dt.Rows) {
            $res = [int]$row["ResultsFound"]
            $tag = if ($res -le 1) { $lowCount++; "[ALERTA]" } else { "[OK]    " }
            Write-Output "  $tag Query #$($row['Id']) | $($row['Scope'])/$($row['TargetStack']) | Cards: $res | $($row['CreatedAt'])"
        }
        if ($lowCount -ge 2) {
            $driftAlerts.Add("Multiplas buscas recentes retornaram <= 1 card (possivel mudanca SDUI na listagem)")
        }
    }

    Write-Output ""
    Write-Output "[3/5] MEMORIA DE RESPOSTAS (SQL LearnedAnswers - Answer Memory)"
    $cmdMem = $conn.CreateCommand()
    $cmdMem.CommandText = @"
IF EXISTS (SELECT * FROM sys.tables WHERE name = 'LearnedAnswers')
    SELECT COUNT(*) AS TotalSaved, ISNULL(SUM(HitCount), 0) AS TotalHits FROM LearnedAnswers
ELSE
    SELECT -1 AS TotalSaved, 0 AS TotalHits
"@
    $adMem = New-Object System.Data.SqlClient.SqlDataAdapter($cmdMem)
    $dtMem = New-Object System.Data.DataTable
    [void]$adMem.Fill($dtMem)
    $saved = [int]$dtMem.Rows[0]["TotalSaved"]
    $hits = [int]$dtMem.Rows[0]["TotalHits"]
    if ($saved -lt 0) {
        Write-Output "  [INFO] Tabela LearnedAnswers sera criada na proxima execucao do app."
    } else {
        Write-Output "  [OK] $saved pergunta(s) memorizada(s) | $hits reutilizacao(oes) acumuladas (0ms, custo zero)."
    }
}
catch {
    Write-Output "  [AVISO] Nao foi possivel consultar SQL Server: $($_.Exception.Message)"
}
finally {
    if ($conn.State -eq 'Open') { $conn.Close() }
}

# 3. Analise de isolamento do modal e seletor de CV no execution.log recente
Write-Output ""
Write-Output "[4/5] ISOLAMENTO DO MODAL SDUI & SELETOR DE CV (execution.log recente)"
$logPath = Join-Path (Get-Location) "wwwroot\logs\execution.log"
if (Test-Path $logPath) {
    $recentLines = Get-Content $logPath -Tail 250 -Encoding UTF8

    # Ultimos 5 registros de [BOTOES NO MODAL]
    $modalBtns = @($recentLines | Where-Object { $_ -match "\[BOT.+ES NO MODAL\]" } | Select-Object -Last 5)
    if ($modalBtns.Count -eq 0) {
        Write-Output "  [INFO] Sem eventos recentes de botoes no modal nas ultimas 250 linhas."
    } else {
        $leaked = @($modalBtns | Where-Object { $_ -match "Pular para pesquisa|Skip to search" })
        if ($leaked.Count -gt 0) {
            Write-Output "  [ALERTA] $($leaked.Count)/$($modalBtns.Count) leituras recentes do modal vazaram menu global ('Pular para pesquisa')."
            $driftAlerts.Add("Isolamento do modal SDUI vazou botoes da pagina global")
        } else {
            Write-Output "  [OK] Isolamento do modal limpo ($($modalBtns.Count)/$($modalBtns.Count) ultimas leituras sem vazamento global)."
        }
    }

    # Checar ultimas deteccoes de secao de curriculo vs leitura de cards
    $cvConfirmCount = @($recentLines | Where-Object { $_ -match "Se.+o de curr.+culo confirmada" }).Count
    $cvReadCount = @($recentLines | Where-Object { $_ -match "CURR.+CULOS NA CONTA|CURR.+CULO ANEXADO" }).Count
    if ($cvConfirmCount -eq 0) {
        Write-Output "  [INFO] Nenhuma etapa de curriculo nas ultimas 250 linhas do log."
    } elseif ($cvReadCount -eq 0) {
        Write-Output "  [ALERTA] Secao de CV confirmada $cvConfirmCount vez(es), mas 0 cards/uploads registrados!"
        $driftAlerts.Add("Seletor de curriculo na Etapa 2 nao conseguiu ler cards nem fazer upload")
    } else {
        Write-Output "  [OK] Seletor de CV operacional ($cvReadCount leitura(s)/upload(s) em $cvConfirmCount etapa(s) recentes)."
    }

    $domDriftLogCount = @($recentLines | Where-Object { $_ -match "DOM DRIFT DETECTADO" }).Count
    if ($domDriftLogCount -gt 0) {
        Write-Output "  [ALERTA] $domDriftLogCount alerta(s) automatico(s) de DOM DRIFT encontrado(s) no log recente."
        $driftAlerts.Add("Alertas automaticos de DOM DRIFT registrados no execution.log")
    }
} else {
    Write-Output "  [INFO] wwwroot/logs/execution.log ainda nao existe."
}

# 4. Snapshots automaticos de DOM Drift
Write-Output ""
Write-Output "[5/5] SNAPSHOTS DE DOM DRIFT (wwwroot/debug/dom-drift)"
$driftDir = Join-Path (Get-Location) "wwwroot\debug\dom-drift"
if (Test-Path $driftDir) {
    $files = @(Get-ChildItem $driftDir -Filter "*.json" | Sort-Object LastWriteTime -Descending | Select-Object -First 5)
    if ($files.Count -eq 0) {
        Write-Output "  [OK] Nenhum snapshot de drift gravado."
    } else {
        Write-Output "  [ALERTA] $($files.Count) snapshot(s) recente(s) encontrado(s):"
        foreach ($f in $files) {
            Write-Output "    - $($f.Name) ($($f.LastWriteTime))"
        }
        $driftAlerts.Add("Snapshots de DOM Drift presentes em wwwroot/debug/dom-drift/")
    }
} else {
    Write-Output "  [OK] Nenhum alerta de DOM Drift gravado ate o momento."
}

Write-Output ""
Write-Output "===================================================================="
if ($driftAlerts.Count -eq 0) {
    Write-Output "   VEREDITO FINAL: SAUDAVEL (Zero sinais de DOM Drift no LinkedIn)"
} else {
    Write-Output "   VEREDITO FINAL: ATENCAO - $($driftAlerts.Count) ALERTA(S) DE DOM DRIFT"
    foreach ($a in $driftAlerts) {
        Write-Output "   -> $a"
    }
}
Write-Output "===================================================================="
