$ErrorActionPreference = 'Stop'

function Invoke-TestGroup($filter, $file) {
    Write-Host "Running tests: $file"
    dotnet test Tests/Tests.csproj -c Release --no-build --no-restore --filter $filter --logger "trx;LogFileName=$file" --logger 'console;verbosity=normal'
    if ($LASTEXITCODE -ne 0) { throw "Test group failed: $filter" }
}

function Get-FreePort {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { return $listener.LocalEndpoint.Port } finally { $listener.Stop() }
}

Invoke-TestGroup 'FullyQualifiedName~Tests.UnitTests' 'unit.trx'
$containerName = 'fitness-ci-' + [guid]::NewGuid().ToString('N')
$dbPort = Get-FreePort
$appPort = Get-FreePort
$server = $null
$created = $false
try {
    $env:MSSQL_SA_PASSWORD = 'Ci!' + [guid]::NewGuid().ToString('N')
    Write-Host 'Starting temporary SQL Server for HTTP tests'
    docker --context desktop-linux run -d --name $containerName -p "127.0.0.1:${dbPort}:1433" -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD mcr.microsoft.com/mssql/server:2022-latest
    if ($LASTEXITCODE -ne 0) { throw 'SQL Server container could not start' }
    $created = $true
    $env:SQLCMDPASSWORD = $env:MSSQL_SA_PASSWORD
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        $ErrorActionPreference = 'Continue'
        try {
            docker --context desktop-linux exec -e SQLCMDPASSWORD $containerName /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -l 2 -Q 'SELECT 1' 2>$null | Out-Null
        } finally { $ErrorActionPreference = 'Stop' }
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 3
    }
    if (-not $ready) { throw 'SQL Server did not become ready' }
    $connection = "Server=tcp:127.0.0.1,$dbPort;User Id=sa;Password=$env:MSSQL_SA_PASSWORD;TrustServerCertificate=True;MultipleActiveResultSets=true;"
    $env:DB_CONNECTION_STRING = "${connection}Database=FitnessCenterDb;"
    $env:REPLICA_DB_CONNECTION_STRING = "${connection}Database=FitnessCenterDb_Replica;"
    $env:ASPNETCORE_URLS = "http://127.0.0.1:$appPort"
    $env:FITNESS_API_URL = $env:ASPNETCORE_URLS
    $env:APP_MODE = 'ci'
    $env:FITNESS_EXPECTED_APP_MODE = 'ci'
    Write-Host 'Starting the Release build for HTTP tests'
    $serverFolder = (Resolve-Path 'Server/bin/Release/net9.0').Path
    $serverOutput = [IO.Path]::GetTempFileName()
    $serverError = [IO.Path]::GetTempFileName()
    $server = Start-Process dotnet -ArgumentList 'Server.dll' -WorkingDirectory $serverFolder -RedirectStandardOutput $serverOutput -RedirectStandardError $serverError -PassThru -WindowStyle Hidden
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        if ($server.HasExited) { break }
        try { Invoke-RestMethod "$env:FITNESS_API_URL/api/consensus/status" -TimeoutSec 3 | Out-Null; $ready = $true; break } catch { Start-Sleep -Seconds 2 }
    }
    if (-not $ready) {
        Get-Content -LiteralPath $serverOutput, $serverError -Tail 20
        throw 'Application did not become ready'
    }
    Invoke-TestGroup 'FullyQualifiedName~Tests.KubernetesIntegrationTests&FullyQualifiedName!~ShouldHandleMultipleConcurrentRequests' 'integration.trx'
    Invoke-TestGroup 'FullyQualifiedName~ShouldHandleMultipleConcurrentRequests' 'load.trx'
}
finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id -Force }
    if ($serverOutput) { Remove-Item -LiteralPath $serverOutput -ErrorAction SilentlyContinue }
    if ($serverError) { Remove-Item -LiteralPath $serverError -ErrorAction SilentlyContinue }
    if ($created) { docker --context desktop-linux rm -f $containerName | Out-Null }
    Remove-Item Env:MSSQL_SA_PASSWORD, Env:SQLCMDPASSWORD, Env:DB_CONNECTION_STRING, Env:REPLICA_DB_CONNECTION_STRING -ErrorAction SilentlyContinue
}
