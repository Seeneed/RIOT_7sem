$ErrorActionPreference = 'Stop'
if (-not $env:IMAGE_TAG) { throw 'IMAGE_TAG is missing' }
$image = "fitness-server:$env:IMAGE_TAG"
$kubeArgs = @('--context', 'docker-desktop', '-n', 'fitness-center')
$actualImage = kubectl @kubeArgs get deployment fitness-server -o 'jsonpath={.spec.template.spec.containers[0].image}'
if ($LASTEXITCODE -ne 0 -or $actualImage -ne $image) { throw 'The deployed image does not match the build image' }
kubectl @kubeArgs get deployments,pods
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect Kubernetes resources' }

$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = $listener.LocalEndpoint.Port
$listener.Stop()
$forward = Start-Process kubectl -ArgumentList @('--context', 'docker-desktop', '-n', 'fitness-center', 'port-forward', 'service/fitness-server', "${port}:5000") -PassThru -WindowStyle Hidden
try {
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        if ($forward.HasExited) { throw 'Port forwarding exited' }
        try {
            Invoke-RestMethod "http://127.0.0.1:$port/api/consensus/status" -TimeoutSec 3 | Out-Null
            $mode = Invoke-RestMethod "http://127.0.0.1:$port/api/debug/app-mode" -TimeoutSec 3
            if ($mode -ne 'kubernetes') { throw "Unexpected application mode: $mode" }
            $ready = $true
            break
        } catch { Start-Sleep -Seconds 1 }
    }
    if (-not $ready) { throw 'Service did not respond with the expected application mode' }
    Write-Host "Deployment and Service verified for $image"
}
finally {
    if (-not $forward.HasExited) { Stop-Process -Id $forward.Id -Force }
}
