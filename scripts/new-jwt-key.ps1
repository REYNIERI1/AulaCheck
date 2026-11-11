# Genera una clave de firma JWT aleatoria (512 bits) SOLO para desarrollo local de AulaCheck.
# La escribe en backend\src\AulaCheck.Api\appsettings.Development.local.json (ignorado por Git).
# No usa user-secrets ni variables de entorno (ambos viven fuera del proyecto). No muestra la clave.
# Nota: mensajes en ASCII para que Windows PowerShell 5.1 lo interprete sin problemas de codificacion.
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$file = Join-Path $root 'backend\src\AulaCheck.Api\appsettings.Development.local.json'

if ((Test-Path $file) -and -not $Force) {
    "Ya existe $file. Usa -Force para regenerar la clave (invalida los tokens emitidos)."
    exit 0
}

$bytes = New-Object byte[] 64
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
$key = [Convert]::ToBase64String($bytes)

$json = [ordered]@{ Jwt = [ordered]@{ SigningKey = $key } } | ConvertTo-Json -Depth 3
[System.IO.File]::WriteAllText($file, $json, (New-Object System.Text.UTF8Encoding($false)))

Push-Location $root
try {
    git check-ignore -q -- $file
    if ($LASTEXITCODE -ne 0) { throw "ATENCION: $file NO esta ignorado por Git." }
} finally { Pop-Location }
'Clave JWT de desarrollo generada (512 bits) en ' + $file + ' - ignorada por Git.'
