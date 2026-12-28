# Run from the repository root after building the normal OpenPulse images.
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('start', 'cut', 'restore', 'stop')]
    [string]$Action
)

$ErrorActionPreference = 'Stop'
$worker = 'openpulse-lab-worker'
$uplink = 'openpulse-lab-uplink'
$compose = @('compose', '-p', 'openpulse-lab', '-f', (Join-Path $PSScriptRoot 'compose.outage.yml'))

if ($Action -in 'cut', 'restore') {
    if ($Action -eq 'cut') {
        docker network disconnect $uplink $worker
    } else {
        docker network connect $uplink $worker
    }
    if ($LASTEXITCODE -ne 0) { throw "Lab network command failed: $Action" }
    return
}

$oldPassword = $env:LAB_DB_PASSWORD
$oldSigningKey = $env:LAB_SIGNING_KEY
try {
    $env:LAB_DB_PASSWORD = [guid]::NewGuid().ToString('N')
    $env:LAB_SIGNING_KEY = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
    if ($Action -eq 'stop') {
        docker @compose down
        if ($LASTEXITCODE -ne 0) { throw 'Could not stop the lab.' }
        return
    }
    $existing = docker @compose ps -aq
    if ($LASTEXITCODE -ne 0) { throw 'Could not check the lab.' }
    if ($existing) { throw 'Lab already exists. Use restore to reconnect, or stop to discard the lab before starting again.' }
    docker @compose up -d --no-build --wait --wait-timeout 100
    if ($LASTEXITCODE -ne 0) { throw 'Could not start the lab. Build the application images with docker compose build.' }
    Write-Host 'Lab ready at http://127.0.0.1:18081/register'
    Write-Host 'Use a disposable account. Stopping the lab discards its data.'
} finally {
    $env:LAB_DB_PASSWORD = $oldPassword
    $env:LAB_SIGNING_KEY = $oldSigningKey
}
