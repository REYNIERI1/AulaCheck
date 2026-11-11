# Aplica las migraciones de EF Core SOLO sobre AulaCheckDB.
# 1) Lee la cadena de conexión de appsettings.Development.json.
# 2) Muestra el servidor y la base destino, y aborta si la base no es exactamente "AulaCheckDB".
# 3) Ejecuta "dotnet ef database update" con esa cadena explícita (configuración Release, para no chocar con una API en ejecución).
param(
    [string]$Migration = '',          # vacío = la última migración
    [switch]$WhatIf                   # solo muestra el destino y las migraciones pendientes
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $PSScriptRoot 'dotnet.ps1'
$settings = Join-Path $root 'backend\src\AulaCheck.Api\appsettings.Development.json'
$expectedDb = 'AulaCheckDB'

$cs = (Get-Content $settings -Raw | ConvertFrom-Json).ConnectionStrings.AulaCheckDb
if (-not $cs) { throw "No se encontró ConnectionStrings:AulaCheckDb en $settings" }
$b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder($cs)

Write-Host "============================================================"
Write-Host " Servidor destino : $($b.DataSource)"
Write-Host " Base destino     : $($b.InitialCatalog)"
Write-Host " Autenticación    : $(if ($b.IntegratedSecurity) { 'Windows' } else { 'SQL (NO permitido)' })"
Write-Host "============================================================"
if ($b.InitialCatalog -cne $expectedDb) { throw "ABORTADO: la base destino '$($b.InitialCatalog)' no es '$expectedDb'." }
if (-not $b.IntegratedSecurity) { throw "ABORTADO: solo se permite autenticación de Windows." }
Write-Host "Verificación OK: la base destino es exactamente '$expectedDb'."

Push-Location (Join-Path $root 'backend')
try {
    & $dotnet tool restore | Out-Null
    $common = @('--project', 'src\AulaCheck.Infrastructure', '--startup-project', 'src\AulaCheck.Api', '--configuration', 'Release', '--connection', $cs)
    Write-Host "`n--- Migraciones (aplicadas / pendientes):"
    & $dotnet ef migrations list @common
    if ($LASTEXITCODE -ne 0) { throw "Falló 'ef migrations list'." }
    if ($WhatIf) { Write-Host "`n-WhatIf: no se aplicó ningún cambio."; return }

    Write-Host "`n--- Aplicando migraciones sobre [$($b.DataSource)].[$expectedDb] ..."
    $args2 = @('ef', 'database', 'update')
    if ($Migration) { $args2 += $Migration }
    & $dotnet @args2 @common
    if ($LASTEXITCODE -ne 0) { throw "Falló 'ef database update'." }
}
finally { Pop-Location }
