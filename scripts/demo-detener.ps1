# Detiene SOLO lo que inicio AulaCheck: la API del puerto 5250 y el emulador exclusivo (5556).
# No toca otros emuladores, Android Studio ni otras aplicaciones.
# Mensajes en ASCII (PowerShell 5.1).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Emulador exclusivo
& (Join-Path $root 'scripts\emulador.ps1') -Accion Detener

# API de AulaCheck (proceso lanzado con run-api.ps1)
$pidFile = Join-Path $root '.tools\api-demo.pid'
if (Test-Path $pidFile) { Stop-Process -Id ([int](Get-Content $pidFile)) -Force -ErrorAction SilentlyContinue }
$dueno = (Get-NetTCPConnection -LocalPort 5250 -State Listen -ErrorAction SilentlyContinue).OwningProcess | Select-Object -First 1
if ($dueno) {
    $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$dueno"
    if ($proc -and ($proc.ExecutablePath -like "$root\*" -or $proc.CommandLine -like '*AulaCheck.Api*')) {
        Stop-Process -Id $dueno -Force -ErrorAction SilentlyContinue
    } else {
        Write-Host 'El puerto 5250 lo usa un proceso que no es de AulaCheck; no se detiene.'
    }
}
Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
    Where-Object { $_.ExecutablePath -like "$root\.dotnet\*" -and $_.CommandLine -like '*AulaCheck.Api*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep 2
$libre = -not (Get-NetTCPConnection -LocalPort 5250 -State Listen -ErrorAction SilentlyContinue)
Write-Host "API detenida (puerto 5250 libre: $libre)."
