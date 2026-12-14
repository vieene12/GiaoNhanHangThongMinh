#requires -Version 5.1
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Data

function Set-SdmsDemoSeederSession {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [System.Security.SecureString]$ConnectionString
    )

    $builder = $null
    $buffer = [IntPtr]::Zero
    try {
        try {
            $buffer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($ConnectionString)
            $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new(
                [Runtime.InteropServices.Marshal]::PtrToStringBSTR($buffer))
        }
        catch {
            # Parser exceptions can contain user-supplied keywords; never forward them.
            throw [ArgumentException]::new('Invalid SQL connection-string format. Paste only the connection string, without PowerShell commands.')
        }
        finally {
            if ($buffer -ne [IntPtr]::Zero) {
                [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($buffer)
                $buffer = [IntPtr]::Zero
            }
        }

        if (-not [string]::Equals($builder['Data Source'], 'SDMS_Production.mssql.somee.com', [StringComparison]::OrdinalIgnoreCase)) {
            throw [ArgumentException]::new('Server must be exactly SDMS_Production.mssql.somee.com. No environment variables were changed.')
        }
        if (-not [string]::Equals($builder['Initial Catalog'], 'SDMS_Production', [StringComparison]::Ordinal)) {
            throw [ArgumentException]::new('Database must be exactly SDMS_Production. No environment variables were changed.')
        }
        if ($builder['Integrated Security'] -or [string]::IsNullOrWhiteSpace($builder['User ID']) -or
            [string]::IsNullOrWhiteSpace($builder['Password'])) {
            throw [ArgumentException]::new('Somee SQL authentication requires a non-empty User ID and Password.')
        }
        if ($builder['Failover Partner'] -or $builder['AttachDbFilename'] -or $builder['User Instance'] -or
            $builder['Context Connection'] -or $builder['Network Library'] -or
            $builder['ApplicationIntent'] -ne [System.Data.SqlClient.ApplicationIntent]::ReadWrite) {
            throw [ArgumentException]::new('Alternate routing, attached databases, context connections and custom network libraries are not allowed.')
        }

        $builder['Persist Security Info'] = $false
        [Environment]::SetEnvironmentVariable('ConnectionStrings__DefaultConnection', $builder.ToString(), 'Process')
        [Environment]::SetEnvironmentVariable('SDMS_DEMO_PASSWORD', 'Demo123@', 'Process')
        $seederDll = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../publish-seeder/SDMS.dll'))
        $command = "dotnet '" + $seederDll.Replace("'", "''") + "' --seed-demo --database SDMS_Production --orders 1000 --seed 20261213 --as-of 2026-12-13"
        return [pscustomobject]@{
            Server = 'SDMS_Production.mssql.somee.com'
            Database = 'SDMS_Production'
            Command = $command
        }
    }
    finally {
        if ($null -ne $builder) { $builder.Clear() }
    }
}

# Dot-sourcing exposes validation for offline tests; neither entry point runs the seeder.
if ($MyInvocation.InvocationName -ne '.') {
    $secret = Read-Host 'Paste the Somee SQL connection string (hidden; no PowerShell commands)' -AsSecureString
    try {
        $prepared = Set-SdmsDemoSeederSession -ConnectionString $secret
        Write-Host ('Validated offline: Server=' + $prepared.Server + '; Database=' + $prepared.Database)
        Write-Host 'Secrets are set for this PowerShell process only. No database connection or seeder execution occurred.'
        Write-Host 'Run the following command manually only when ready:'
        Write-Output $prepared.Command
    }
    finally {
        $secret.Dispose()
    }
}
