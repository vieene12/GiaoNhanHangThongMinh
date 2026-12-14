param([Parameter(Mandatory = $true)][string]$BackupPath)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskWork = Join-Path $taskRoot 'obj/SomeeRehearsalAudit'
$taskBackup = (Resolve-Path -LiteralPath $BackupPath).Path
$env:SDMS_SQL_TEST_SERVER = '.\SQLEXPRESS'
$env:SDMS_SQL_TEST_CREATED_DATABASES = Join-Path $taskWork 'created-databases.txt'
$env:SDMS_ACCEPTANCE_BACKUP = $taskBackup
$env:SDMS_ACCEPTANCE_FIXTURE = Join-Path $taskWork 'acceptance-fixture.json'
$env:SDMS_BROWSER_DEPENDENCIES = Join-Path $taskWork 'browser/node_modules'
$env:SDMS_E2E_ARTIFACTS = Join-Path $taskWork 'e2e'
$taskSite = Join-Path $taskWork 'site'
$taskDll = Join-Path $taskSite 'SDMS.dll'
if (-not (Test-Path -LiteralPath $taskDll)) { throw 'Publish the isolated site before E2E.' }
if (Test-Path -LiteralPath (Join-Path $taskSite 'appsettings.Production.json')) { throw 'Production configuration must not be in the test site.' }
$taskWeb = $null
Push-Location $taskRoot
try {
    foreach ($taskPhase in 1..4) {
        $taskRestoreLog = Join-Path $taskWork "e2e-restore-$taskPhase.log"
        & dotnet test tests/SDMS.Tests/SDMS.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~Phase1CopyAcceptanceTests' --logger "trx;LogFileName=e2e-restore-$taskPhase.trx" --results-directory (Join-Path $taskWork 'TestResults') *> $taskRestoreLog
        if ($LASTEXITCODE -ne 0) { throw "Restore/preservation test failed for E2E phase $taskPhase; inspect the private log." }
        $taskFixture = Get-Content -LiteralPath $env:SDMS_ACCEPTANCE_FIXTURE -Raw | ConvertFrom-Json
        if ($taskFixture.database -notmatch '^SDMS_Acceptance_[a-f0-9]{10}$') { throw 'Refusing a non-fixture database.' }
        # The Framework parser uses the older spelling; the runtime connection remains unchanged.
        $taskValidationConnection = $taskFixture.connection -replace '(?i)Trust Server Certificate=', 'TrustServerCertificate='
        $taskConnection = New-Object System.Data.SqlClient.SqlConnectionStringBuilder($taskValidationConnection)
        if ($taskConnection.DataSource -ne '.\SQLEXPRESS' -or $taskConnection.InitialCatalog -ne $taskFixture.database -or -not $taskConnection.IntegratedSecurity) { throw 'Refusing a non-local fixture connection.' }
        $taskPort = 5198
        while (Get-NetTCPConnection -LocalPort $taskPort -State Listen -ErrorAction SilentlyContinue) {
            $taskPort++
            if ($taskPort -gt 5210) { throw 'No free isolated E2E port.' }
        }
        $env:SDMS_E2E_BASE_URL = "http://127.0.0.1:$taskPort"
        $env:ASPNETCORE_ENVIRONMENT = 'Production'
        $env:DOTNET_ENVIRONMENT = 'Production'
        $env:ConnectionStrings__DefaultConnection = $taskFixture.connection
        $env:Logging__LogLevel__Default = 'Warning'
        $taskOut = Join-Path $taskWork "web-$taskPhase.log"
        $taskErr = Join-Path $taskWork "web-$taskPhase.err"
        $taskWeb = Start-Process -FilePath 'dotnet' -ArgumentList @('"' + $taskDll + '"', '--urls', $env:SDMS_E2E_BASE_URL) -WorkingDirectory $taskSite -WindowStyle Hidden -RedirectStandardOutput $taskOut -RedirectStandardError $taskErr -PassThru
        @{ pid = $taskWeb.Id; dll = $taskDll; phase = $taskPhase } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskWork 'web-process.json')
        $taskReady = $false
        foreach ($taskAttempt in 1..60) {
            if ($taskWeb.HasExited) { throw "Isolated E2E host exited in phase $taskPhase; inspect private host logs." }
            try {
                $taskResponse = Invoke-WebRequest -Uri "$env:SDMS_E2E_BASE_URL/Identity/Account/Login" -UseBasicParsing -TimeoutSec 2
                if ($taskResponse.StatusCode -eq 200) { $taskReady = $true; break }
            } catch { Start-Sleep -Milliseconds 500 }
        }
        if (-not $taskReady) { throw "E2E host was not ready in phase $taskPhase." }
        $taskBrowserLog = Join-Path $taskWork "e2e-$taskPhase.log"
        & node "tests/phase$taskPhase-browser-acceptance.cjs" *> $taskBrowserLog
        $taskExit = $LASTEXITCODE
        # Never expose even a generated fixture password through browser error diagnostics.
        $taskLog = (Get-Content -LiteralPath $taskBrowserLog -Raw).Replace($taskFixture.password, '[REDACTED]').Replace($taskFixture.connection, '[LOCAL FIXTURE CONNECTION]')
        Set-Content -LiteralPath $taskBrowserLog -Value $taskLog
        if ($taskExit -ne 0) {
            Write-Output ($taskLog.Substring([Math]::Max(0, $taskLog.Length - 4500)))
            throw "E2E phase $taskPhase failed. Its database is registered for cleanup."
        }
        Write-Output "PASS E2E phase $taskPhase on a fresh restored copy."
        Stop-Process -Id $taskWeb.Id -Force
        $taskWeb.WaitForExit()
        $taskWeb = $null
    }
} finally {
    if ($taskWeb -and -not $taskWeb.HasExited) { Stop-Process -Id $taskWeb.Id -Force }
    Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
    Pop-Location
}
