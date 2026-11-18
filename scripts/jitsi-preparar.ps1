# Prepara (una vez) la configuracion LOCAL del entorno "Jitsi" (pruebas de reuniones reales con JaaS):
# genera backend\src\AulaCheck.Api\appsettings.Jitsi.local.json (ignorado por Git) con una clave JWT propia y los datos de
# JaaS tomados de poc\jitsi\config.local.json. No imprime ningun secreto. Mensajes en ASCII (Windows PowerShell 5.1).
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'poc\jitsi\config.local.json'
$pem = Join-Path $root 'poc\jitsi\secretos\jaas-private.pem'
$out = Join-Path $root 'backend\src\AulaCheck.Api\appsettings.Jitsi.local.json'
if (-not (Test-Path $src)) { throw 'Falta poc\jitsi\config.local.json (credenciales de JaaS).' }
if (-not (Test-Path $pem)) { throw 'Falta poc\jitsi\secretos\jaas-private.pem' }
if ((Test-Path $out) -and -not $Force) { Write-Host 'La configuracion local ya existe (usa -Force para regenerarla).'; return }
$c = Get-Content $src -Raw | ConvertFrom-Json
$kb = New-Object byte[] 64; $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($kb); $rng.Dispose()
$j = [ordered]@{
    Jwt = [ordered]@{ SigningKey = [Convert]::ToBase64String($kb) }
    Jitsi = [ordered]@{ AppId = $c.AppId; ApiKeyId = $c.ApiKeyId; RutaClavePrivada = $pem; WebhookSecret = $c.WebhookSecret; WebhookAuthorization = $c.WebhookAuthorization }
} | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText($out, $j, (New-Object Text.UTF8Encoding($false)))
Push-Location $root
try { git check-ignore -q -- $out; if ($LASTEXITCODE -ne 0) { throw "ATENCION: $out NO esta ignorado por Git." } } finally { Pop-Location }
Write-Host 'Configuracion local del entorno Jitsi generada (ignorada por Git).'
