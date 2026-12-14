$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskWork = Join-Path $taskRoot 'obj/SomeeRehearsalAudit'
$taskBefore = Get-Content -LiteralPath (Join-Path $taskWork 'databases-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$taskNames = @(Get-Content -LiteralPath (Join-Path $taskWork 'created-databases.txt') | Where-Object { $_ } | Sort-Object -Unique)
foreach ($taskName in $taskNames) {
    if ($taskName -notmatch '^SDMS_(Phase[1-4]_Test|MigrationReview_Test|Acceptance)_[a-f0-9]{10,32}$' -or $taskBefore.name -contains $taskName) {
        throw 'Cleanup refused: an entry is not a new database owned by this test run.'
    }
}
if (Test-Path -LiteralPath (Join-Path $taskWork 'web-process.json')) {
    $taskWeb = Get-Content -LiteralPath (Join-Path $taskWork 'web-process.json') -Raw | ConvertFrom-Json
    $taskProcess = Get-CimInstance Win32_Process -Filter "ProcessId=$($taskWeb.pid)"
    if ($taskProcess -and $taskProcess.CommandLine.Contains($taskWeb.dll)) { throw 'Stop the owned E2E host before database cleanup.' }
}
if ($env:COMPUTERNAME -notmatch '^[a-zA-Z0-9-]+$') { throw 'Unexpected local machine identifier.' }
$taskSql = "SET NOCOUNT ON; IF CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))<>N'$env:COMPUTERNAME' OR CONVERT(nvarchar(128),SERVERPROPERTY('InstanceName'))<>N'SQLEXPRESS' THROW 51000,N'Cleanup requires the local SQL Express instance.',1;`r`n"
foreach ($taskName in $taskNames) {
    $taskSql += "IF DB_ID(N'$taskName') IS NOT NULL BEGIN ALTER DATABASE [$taskName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$taskName]; PRINT N'DROPPED $taskName'; END;`r`n"
}
$taskSqlFile = Join-Path $taskWork 'cleanup-databases.sql'
Set-Content -LiteralPath $taskSqlFile -Value $taskSql -Encoding UTF8
& sqlcmd -S '.\SQLEXPRESS' -E -d master -b -i $taskSqlFile -o (Join-Path $taskWork 'cleanup-databases.log')
if ($LASTEXITCODE -ne 0) { throw 'Database cleanup failed; inspect its scoped log.' }
Write-Output "Cleaned only the $($taskNames.Count) registered test database names; all pre-existing databases were excluded."
