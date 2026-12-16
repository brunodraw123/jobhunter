param(
    [int]$Days = 7,
    [string]$ConnectionString = "Server=localhost;Database=JobHunterDb;Integrated Security=True;TrustServerCertificate=True;"
)

$ErrorActionPreference = "Stop"

$conn = New-Object System.Data.SqlClient.SqlConnection($ConnectionString)
try {
    $conn.Open()

    function Invoke-AuditQuery {
        param([string]$Title, [string]$Sql)
        Write-Output ""
        Write-Output "==================== $Title ===================="
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = $Sql
        [void]$cmd.Parameters.AddWithValue("@Days", $Days)
        $adapter = New-Object System.Data.SqlClient.SqlDataAdapter($cmd)
        $dt = New-Object System.Data.DataTable
        [void]$adapter.Fill($dt)
        if ($dt.Rows.Count -eq 0) {
            Write-Output "(Sem registros nos últimos $Days dias)"
        } else {
            $dt | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Output
        }
    }

    Invoke-AuditQuery -Title "SEARCH QUERIES HEALTH (ULTIMOS $Days DIAS)" -Sql @"
SELECT
    Platform,
    Scope,
    TargetStack,
    COUNT(*) AS Buscas,
    AVG(CAST(ResultsFound AS FLOAT)) AS MediaCards,
    MIN(ResultsFound) AS MinCards,
    MAX(ResultsFound) AS MaxCards
FROM JobSearchQueries
WHERE CreatedAt >= DATEADD(DAY, -@Days, GETUTCDATE())
GROUP BY Platform, Scope, TargetStack
ORDER BY Buscas DESC
"@

    Invoke-AuditQuery -Title "RECENT SEARCH QUERIES (TOP 10)" -Sql @"
SELECT TOP 10
    Id,
    Platform,
    Scope,
    TargetStack,
    DatePosted,
    ResultsFound,
    CreatedAt
FROM JobSearchQueries
ORDER BY Id DESC
"@

    Invoke-AuditQuery -Title "DISCARD / AUDIT REASONS (ULTIMOS $Days DIAS)" -Sql @"
SELECT TOP 15
    Decision,
    RejectionReason,
    COUNT(*) AS Qty
FROM JobAuditLogs
WHERE CreatedAt >= DATEADD(DAY, -@Days, GETUTCDATE())
GROUP BY Decision, RejectionReason
ORDER BY Qty DESC
"@

    Invoke-AuditQuery -Title "APPLICATIONS SUMMARY (TOTAL)" -Sql @"
SELECT
    Platform,
    Status,
    COUNT(*) AS Qty
FROM JobApplications
GROUP BY Platform, Status
ORDER BY Qty DESC
"@

    Invoke-AuditQuery -Title "RECENT CAPTURED / APPLIED JOBS (TOP 10)" -Sql @"
SELECT TOP 10
    Id,
    Platform,
    Status,
    DetectedStack,
    JobTitle,
    Company,
    Location,
    CreatedAt
FROM JobApplications
ORDER BY Id DESC
"@
}
finally {
    if ($conn.State -eq 'Open') { $conn.Close() }
}
