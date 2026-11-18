# Enciende el entorno de PRUEBAS Jitsi: API (entorno "Jitsi", base AulaCheckJitsi) en 127.0.0.1:5280 + tunel con nombre
# "aulacheck-jitsi" -> https://aulacheck-test.example.com. No toca la API de feria (5260) ni su tunel.
# Mensajes en ASCII (Windows PowerShell 5.1). Ejecutar SIN canalizar la salida (| tail se cuelga).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$port = 5280
$host_ = 'aulacheck-test.example.com'
$cfDir = Join-Path $root '.tools\cloudflared'
$cf = Join-Path $cfDir 'cloudflared.exe'
$cred = Join-Path $cfDir 'credenciales-jitsi.json'
$pidFile = Join-Path $root '.tools\jitsi.pids.json'
$apiProj = Join-Path $root 'backend\src\AulaCheck.Api'
$outDir = Join-Path $root '.tools\build\jitsi-api'
$logs = Join-Path $root '.tools'
if (-not (Test-Path $cred)) { throw 'Falta .tools\cloudflared\credenciales-jitsi.json (tunel no creado).' }
if (-not (Test-Path (Join-Path $apiProj 'appsettings.Jitsi.local.json'))) { throw 'Falta la configuracion local. Ejecuta primero scripts\jitsi-preparar.ps1' }
if (Test-Path $pidFile) { throw 'El entorno Jitsi ya esta marcado como encendido. Ejecuta scripts\jitsi-detener.ps1 primero.' }
if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { throw "El puerto $port esta ocupado." }

$tunnelId = (Get-Content $cred -Raw | ConvertFrom-Json).TunnelID
$config = Join-Path $cfDir 'config-jitsi.yml'
@("tunnel: $tunnelId", "credentials-file: $cred", 'ingress:', "  - hostname: $host_", "    service: http://127.0.0.1:$port", '  - service: http_status:404') | Set-Content -Path $config -Encoding ASCII

Write-Host 'Compilando la API (Debug, carpeta aparte)...'
& (Join-Path $PSScriptRoot 'dotnet.ps1') build (Join-Path $apiProj 'AulaCheck.Api.csproj') -c Debug --nologo -v q "-p:OutDir=$outDir\" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Fallo la compilacion de la API.' }

$cmd = "`$env:ASPNETCORE_ENVIRONMENT='Jitsi'; `$env:ASPNETCORE_URLS='http://127.0.0.1:$port'; `$env:ASPNETCORE_CONTENTROOT='$apiProj'; & '$(Join-Path $PSScriptRoot 'dotnet.ps1')' '$outDir\AulaCheck.Api.dll'"
$api = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $cmd) -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $logs 'jitsi-api.log') -RedirectStandardError (Join-Path $logs 'jitsi-api.err.log')
$ok = $false
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Seconds 2
    try { if ((Invoke-WebRequest "http://127.0.0.1:$port/health" -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200) { $ok = $true; break } } catch { }
}
if (-not $ok) { Stop-Process -Id $api.Id -Force -ErrorAction SilentlyContinue; throw 'La API no respondio. Revisa .tools\jitsi-api.err.log' }
Write-Host 'API de pruebas lista (127.0.0.1:5280).'

$env:TUNNEL_ORIGIN_CERT = Join-Path $cfDir 'cert.pem'
$tun = Start-Process -FilePath $cf -ArgumentList @('tunnel', '--config', $config, '--no-autoupdate', 'run') -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $logs 'jitsi-tunel.log') -RedirectStandardError (Join-Path $logs 'jitsi-tunel.err.log')
@{ api = $api.Id; tunel = $tun.Id; inicio = (Get-Date).ToString('s') } | ConvertTo-Json | Set-Content $pidFile -Encoding ASCII
$pub = $false
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Seconds 2
    try { if ((Invoke-WebRequest "https://$host_/health" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200) { $pub = $true; break } } catch { }
}
if ($pub) { Write-Host "LISTO: https://$host_ responde." } else { Write-Host 'ATENCION: el tunel aun no responde por HTTPS (puede tardar; revisa .tools\jitsi-tunel.err.log).' }
