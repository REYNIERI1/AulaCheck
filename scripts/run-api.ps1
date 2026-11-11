# Ejecuta la API de AulaCheck en http://localhost:5250 con el SDK local.
# Antes de arrancar verifica que el puerto esté libre. No toca otros procesos.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$port = 5250

if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) {
    Write-Error "El puerto $port está ocupado por otro proceso. AulaCheck no se iniciará para no interferir."
    exit 1
}

$env:ASPNETCORE_ENVIRONMENT = 'Development'
& (Join-Path $PSScriptRoot 'dotnet.ps1') run --project (Join-Path $root 'backend\src\AulaCheck.Api') --launch-profile http
exit $LASTEXITCODE
