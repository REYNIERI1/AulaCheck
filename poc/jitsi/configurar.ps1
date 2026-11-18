# Configura las credenciales de JaaS para la POC. EJECUTAR EN TU PROPIA TERMINAL (no pegues secretos en el chat).
# Escribe poc\jitsi\config.local.json y copia la clave privada a poc\jitsi\secretos\ (ambos ignorados por Git).
# Mensajes en ASCII (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'
$lab = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $lab)
$cfg = Join-Path $lab 'config.local.json'
$pem = Join-Path $lab 'secretos\jaas-private.pem'

function Leer-Secreto([string]$msg) {
    $s = Read-Host -Prompt $msg -AsSecureString
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
}

Write-Host 'Configuracion de la POC Jitsi/JaaS (datos solo en archivos locales ignorados por Git).'
$appId = (Read-Host 'AppID (empieza con vpaas-magic-cookie-)').Trim()
$kid = (Read-Host 'API Key ID (kid; se ve como vpaas-magic-cookie-.../abc123)').Trim()
$pemSrc = (Read-Host 'Ruta del archivo de la clave PRIVADA descargada (.pk / .pem)').Trim('" ')
$whsec = (Leer-Secreto 'Signing secret del webhook (whsec_..., no se muestra)').Trim()

if ($appId -notlike 'vpaas-magic-cookie-*') { throw 'El AppID debe empezar con vpaas-magic-cookie-' }
if ($kid -notlike "$appId/*") { throw 'El API Key ID debe empezar con el AppID seguido de /' }
if (-not (Test-Path $pemSrc)) { throw 'No se encontro el archivo de la clave privada.' }
if ($whsec -notlike 'whsec_*') { throw 'El signing secret debe empezar con whsec_' }
$txt = Get-Content $pemSrc -Raw
if ($txt -notmatch 'BEGIN (RSA )?PRIVATE KEY') { throw 'El archivo no parece una clave privada PEM.' }

New-Item -ItemType Directory -Force (Join-Path $lab 'secretos') | Out-Null
Set-Content -Path $pem -Value $txt -Encoding ASCII -NoNewline

# Valor aleatorio para la cabecera Authorization del webhook (segunda capa de autenticacion).
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($bytes); $rng.Dispose()
$auth = 'Bearer ' + [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')

$json = [ordered]@{ AppId = $appId; ApiKeyId = $kid; WebhookSecret = $whsec; WebhookAuthorization = $auth } | ConvertTo-Json
[System.IO.File]::WriteAllText($cfg, $json, (New-Object System.Text.UTF8Encoding($false)))

Push-Location $root
try {
    foreach ($f in @($cfg, $pem)) {
        git check-ignore -q -- $f
        if ($LASTEXITCODE -ne 0) { throw "ATENCION: $f NO esta ignorado por Git. No continues." }
    }
} finally { Pop-Location }

Write-Host ''
Write-Host 'Listo. Archivos guardados y verificados como ignorados por Git.'
Write-Host 'Para el panel de JaaS, en el webhook pega este valor en el campo Authorization (copialo ahora):'
Write-Host $auth
Write-Host ''
Write-Host 'Siguiente paso: poc\jitsi\iniciar.ps1 (te mostrara la URL publica del webhook).'
