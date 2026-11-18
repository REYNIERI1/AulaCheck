# Apaga el entorno de pruebas Jitsi: SOLO los procesos que registro jitsi-iniciar.ps1 (API 5280 y su tunel).
# No toca la API de feria ni su tunel. Mensajes en ASCII.
$root = Split-Path -Parent $PSScriptRoot
$pidFile = Join-Path $root '.tools\jitsi.pids.json'
function Detener-Arbol([int]$id, [string[]]$validos) {
    $p = Get-Process -Id $id -ErrorAction SilentlyContinue
    if (-not $p) { return }
    if ($validos -notcontains $p.ProcessName) { Write-Host "Se omite PID $id ($($p.ProcessName))."; return }
    Get-CimInstance Win32_Process -Filter "ParentProcessId=$id" | ForEach-Object { Detener-Arbol $_.ProcessId @('dotnet', 'AulaCheck.Api', 'powershell') }
    Stop-Process -Id $id -Force -ErrorAction SilentlyContinue
    Write-Host "Detenido PID $id ($($p.ProcessName))."
}
if (Test-Path $pidFile) {
    $d = Get-Content $pidFile -Raw | ConvertFrom-Json
    Detener-Arbol $d.tunel @('cloudflared')
    Detener-Arbol $d.api @('powershell')
    Remove-Item $pidFile -Force
} else { Write-Host 'No hay un entorno Jitsi registrado como encendido.' }
if (Get-NetTCPConnection -LocalPort 5280 -State Listen -ErrorAction SilentlyContinue) { Write-Host 'ATENCION: el puerto 5280 sigue ocupado.' } else { Write-Host 'Entorno Jitsi apagado. Puerto 5280 libre.' }
