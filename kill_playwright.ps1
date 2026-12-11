$procs = Get-Process -Name chrome -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '*ms-playwright*' }
if ($procs) {
    $ramMB = [math]::Round(($procs | Measure-Object -Property WorkingSet64 -Sum).Sum / 1MB, 2)
    Write-Output "Found $($procs.Count) Playwright Chromium processes using $ramMB MB RAM."
    $procs | Stop-Process -Force
    Write-Output "Successfully terminated all Playwright processes! Liberated $ramMB MB RAM."
}
else {
    Write-Output "No orphan Playwright processes found."
}

