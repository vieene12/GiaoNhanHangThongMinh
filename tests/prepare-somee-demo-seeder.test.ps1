#requires -Version 5.1
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../scripts/prepare-somee-demo-seeder.ps1')

$originalConnection = [Environment]::GetEnvironmentVariable('ConnectionStrings__DefaultConnection', 'Process')
$originalPassword = [Environment]::GetEnvironmentVariable('SDMS_DEMO_PASSWORD', 'Process')
$checks = 0
$sentinel = 'unchanged-test-environment'
$fakePassword = 'Offline-Only-Pwd@9;Equals=Yes'

function Assert-Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function New-FakeConnection {
    $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new()
    $builder['Data Source'] = 'SDMS_Production.mssql.somee.com'
    $builder['Initial Catalog'] = 'SDMS_Production'
    $builder['User ID'] = 'offline_parse_test_user'
    $builder['Password'] = $fakePassword
    return $builder
}

function Test-Rejected([string]$Name, [string]$Value) {
    [Environment]::SetEnvironmentVariable('ConnectionStrings__DefaultConnection', $sentinel, 'Process')
    [Environment]::SetEnvironmentVariable('SDMS_DEMO_PASSWORD', $sentinel, 'Process')
    $secure = ConvertTo-SecureString -String $Value -AsPlainText -Force
    $failed = $false
    $output = ''
    try {
        $output = (& { Set-SdmsDemoSeederSession -ConnectionString $secure } *>&1 | Out-String)
    }
    catch {
        $failed = $true
        $output += ($_ | Out-String)
    }
    finally { $secure.Dispose() }
    Assert-Check $failed ('Expected rejection: ' + $Name)
    Assert-Check ($env:ConnectionStrings__DefaultConnection -ceq $sentinel) ('Connection environment changed: ' + $Name)
    Assert-Check ($env:SDMS_DEMO_PASSWORD -ceq $sentinel) ('Demo password environment changed: ' + $Name)
    Assert-Check (-not $output.Contains($fakePassword)) ('Password leaked: ' + $Name)
    Assert-Check (-not $output.Contains('offline_parse_test_user')) ('Credentials leaked: ' + $Name)
    $script:checks++
    Write-Output ('PASS: ' + $Name)
}

try {
    Test-Rejected 'whitespace' ' '
    Test-Rejected 'malformed input' ('not-a-connection-string-' + $fakePassword)
    Test-Rejected 'pasted PowerShell command' ('$env:ConnectionStrings__DefaultConnection = ''Server=SDMS_Production.mssql.somee.com;Database=SDMS_Production;User ID=offline_parse_test_user;Password="' + $fakePassword + '"''')

    foreach ($server in @('localhost', 'other.mssql.somee.com', 'SDMS_Production.mssql.somee.com.attacker.example',
        'tcp:SDMS_Production.mssql.somee.com', 'SDMS_Production.mssql.somee.com,1433')) {
        $builder = New-FakeConnection
        $builder['Data Source'] = $server
        Test-Rejected ('wrong server variant ' + $checks) $builder.ToString()
    }
    foreach ($database in @('master', 'OtherDatabase', 'sdms_production', '')) {
        $builder = New-FakeConnection
        $builder['Initial Catalog'] = $database
        Test-Rejected ('wrong database variant ' + $checks) $builder.ToString()
    }
    foreach ($setting in @('Integrated Security', 'Failover Partner', 'AttachDbFilename', 'User Instance',
        'Context Connection', 'Network Library', 'ApplicationIntent', 'User ID', 'Password')) {
        $builder = New-FakeConnection
        switch ($setting) {
            'Integrated Security' { $builder['Integrated Security'] = $true }
            'Failover Partner' { $builder['Failover Partner'] = 'alternate.example' }
            'AttachDbFilename' { $builder['AttachDbFilename'] = 'C:\offline-test.mdf' }
            'User Instance' { $builder['User Instance'] = $true }
            'Context Connection' { $builder['Context Connection'] = $true }
            'Network Library' { $builder['Network Library'] = 'dbmssocn' }
            'ApplicationIntent' { $builder['ApplicationIntent'] = [System.Data.SqlClient.ApplicationIntent]::ReadOnly }
            'User ID' { $builder['User ID'] = '' }
            'Password' { $builder['Password'] = '' }
        }
        Test-Rejected ('disallowed setting: ' + $setting) $builder.ToString()
    }

    foreach ($useAliases in @($false, $true)) {
        $builder = New-FakeConnection
        $builder['Persist Security Info'] = $true
        $value = $builder.ToString()
        if ($useAliases) {
            $value = $value.Replace('Data Source=', 'Server=').Replace('Initial Catalog=', 'Database=').Replace('Password=', 'Pwd=')
            $value = $value.Replace('SDMS_Production.mssql.somee.com', 'sdms_production.MSSQL.somee.com')
        }
        $secure = ConvertTo-SecureString -String $value -AsPlainText -Force
        try { $prepared = Set-SdmsDemoSeederSession -ConnectionString $secure }
        finally { $secure.Dispose() }
        $actual = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($env:ConnectionStrings__DefaultConnection)
        Assert-Check ($actual['Data Source'] -ieq 'SDMS_Production.mssql.somee.com') 'Valid target was changed.'
        Assert-Check ($actual['Initial Catalog'] -ceq 'SDMS_Production') 'Valid database was changed.'
        Assert-Check ($actual['Password'] -ceq $fakePassword) 'Quoted password delimiters were not preserved.'
        Assert-Check (-not $actual['Persist Security Info']) 'PersistSecurityInfo was not disabled.'
        Assert-Check ($env:SDMS_DEMO_PASSWORD -ceq 'Demo123@') 'Demo password was not prepared.'
        Assert-Check ($prepared.Command.Contains('--database SDMS_Production --orders 1000 --seed 20261213 --as-of 2026-12-13')) 'Wrong manual command.'
        $visible = $prepared | Out-String
        Assert-Check (-not $visible.Contains($fakePassword) -and -not $visible.Contains('offline_parse_test_user')) 'Prepared output contains SQL credentials.'
        $checks++
        Write-Output ('PASS: valid connection and aliases ' + $useAliases)
    }

    function Read-Host {
        param([string]$Prompt, [switch]$AsSecureString)
        Assert-Check $AsSecureString.IsPresent 'The entry point must request masked input.'
        $entryBuilder = New-FakeConnection
        return (ConvertTo-SecureString -String $entryBuilder.ToString() -AsPlainText -Force)
    }
    function dotnet { throw 'The prepare script must never run dotnet.' }
    $entryOutput = & (Join-Path $PSScriptRoot '../scripts/prepare-somee-demo-seeder.ps1') *>&1 | Out-String
    Assert-Check ($entryOutput.Contains('--database SDMS_Production --orders 1000')) 'Entry point did not print the manual command.'
    Assert-Check (-not $entryOutput.Contains($fakePassword) -and -not $entryOutput.Contains('offline_parse_test_user')) 'Entry point leaked SQL credentials.'
    $checks++
    Write-Output 'PASS: masked entry point prepares only; does not run dotnet or print SQL credentials'
    Write-Output ('PASS: ' + $checks + ' offline parse/validate cases; no connections or seeder execution.')
}
finally {
    [Environment]::SetEnvironmentVariable('ConnectionStrings__DefaultConnection', $originalConnection, 'Process')
    [Environment]::SetEnvironmentVariable('SDMS_DEMO_PASSWORD', $originalPassword, 'Process')
}
