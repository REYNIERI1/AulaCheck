# Enciende el laboratorio: receptor (127.0.0.1:5270) + tunel RAPIDO de Cloudflare (URL temporal, sin tocar DNS).
# No toca la API de feria (5260) ni su tunel con nombre. Mensajes en ASCII (Windows PowerShell 5.1).
param([switch]$SinTunel)
$ErrorActionPreference = 'Stop'
$lab = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $lab)
$proj = Join-Path $lab 'Receptor\Receptor.csproj'
$data = Join-Path $lab 'data'
$pidFile = Join-Path $data 'poc.pids.json'
$cf = Join-Path $root '.tools\cloudflared\cloudflared.exe'
$port = 5270

if (-not (Test-Path (Join-Path $lab 'config.local.json'))) { throw 'Falta config.local.json. Ejecuta primero poc\jitsi\configurar.ps1' }
if (Test-Path $pidFile) { throw 'El laboratorio ya esta marcado como encendido. Ejecuta poc\jitsi\detener.ps1 primero.' }
if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { throw "El puerto $port esta ocupado." }
New-Item -ItemType Directory -Force $data | Out-Null

Write-Host 'Compilando el receptor (Debug)...'
& (Join-Path $root 'scripts\dotnet.ps1') build $proj -c Debug --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Fallo la compilacion del receptor.' }

$cmd = "& '$(Join-Path $root 'scripts\dotnet.ps1')' run --project '$proj' -c Debug --no-build --no-launch-profile"
$api = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $cmd) -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $data 'receptor.log') -RedirectStandardError (Join-Path $data 'receptor.err.log')
$ok = $false
for ($i = 0; $i -lt 45; $i++) {
    Start-Sleep -Seconds 2
    try { if ((Invoke-WebRequest "http://127.0.0.1:$port/health" -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200) { $ok = $true; break } } catch { }
}
if (-not $ok) { Stop-Process -Id $api.Id -Force -ErrorAction SilentlyContinue; throw 'El receptor no respondio. Revisa poc\jitsi\data\receptor.err.log' }
Write-Host "Receptor listo: http://127.0.0.1:$port  (laboratorio local)"

$tunPid = 0; $url = ''
if (-not $SinTunel) {
    $tl = Join-Path $data 'tunel.log'; $te = Join-Path $data 'tunel.err.log'
    $tun = Start-Process -FilePath $cf -ArgumentList @('tunnel', '--url', "http://127.0.0.1:$port", '--no-autoupdate') -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput $tl -RedirectStandardError $te
    $tunPid = $tun.Id
    for ($i = 0; $i -lt 30 -and -not $url; $i++) {
        Start-Sleep -Seconds 2
        $m = Select-String -Path $te, $tl -Pattern 'https://[a-z0-9-]+\.trycloudflare\.com' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($m) { $url = [regex]::Match($m.Line, 'https://[a-z0-9-]+\.trycloudflare\.com').Value }
    }
}
@{ receptor = $api.Id; tunel = $tunPid; url = $url; inicio = (Get-Date).ToString('s') } | ConvertTo-Json | Set-Content $pidFile -Encoding ASCII

Write-Host ''
if ($url) { Write-Host "URL del webhook para el panel de JaaS:  $url/webhooks/jaas" } else { Write-Host 'Sin tunel publico (o aun no hay URL). Revisa poc\jitsi\data\tunel.err.log' }
Write-Host 'Laboratorio (solo en este PC): http://127.0.0.1:5270/'
Write-Host 'La URL del tunel rapido cambia cada vez que se enciende: actualiza el webhook en JaaS.'
