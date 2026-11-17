# Deja AulaCheck listo para demostrar: API en el puerto 5250, emulador exclusivo AulaCheck_API36 (5556)
# y la app instalada y abierta en la pantalla de login.
# Uso: scripts\demo-iniciar.ps1                (compila la app normal y la instala; tarda 1-3 minutos)
#      scripts\demo-iniciar.ps1 -SinCompilar   (reutiliza el APK existente; solo si se compilo con este script)
# IMPORTANTE: las pruebas "flutter test integration_test" sobrescriben app-debug.apk con un APK de prueba
# que se queda en el logo de Flutter esperando al probador. Por eso se compila siempre salvo -SinCompilar.
# Mensajes en ASCII (PowerShell 5.1). No imprime contrasenas.
param([switch]$SinCompilar)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$adb = Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'
$apk = Join-Path $root 'mobile\build\app\outputs\flutter-apk\app-debug.apk'
$serial = 'emulator-5556'

function Log($s) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss'), $s) }

# 1. API
if (Get-NetTCPConnection -LocalPort 5250 -State Listen -ErrorAction SilentlyContinue) {
    Log 'La API ya esta en ejecucion (puerto 5250).'
} else {
    Log 'Iniciando la API...'
    $p = Start-Process powershell -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root 'scripts\run-api.ps1') `
        -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $root '.tools\api-demo.log') -RedirectStandardError (Join-Path $root '.tools\api-demo.err')
    $p.Id | Set-Content (Join-Path $root '.tools\api-demo.pid')
    for ($i = 0; $i -lt 180; $i++) { Start-Sleep 1; if (Get-NetTCPConnection -LocalPort 5250 -State Listen -ErrorAction SilentlyContinue) { break } }
    if (-not (Get-NetTCPConnection -LocalPort 5250 -State Listen -ErrorAction SilentlyContinue)) { throw 'La API no arranco en 3 minutos. Revise .tools\api-demo.err' }
}
try { $h = Invoke-WebRequest 'http://localhost:5250/health' -UseBasicParsing -TimeoutSec 60; Log "API responde (/health = $($h.StatusCode))." }
catch { throw 'La API no responde en /health.' }

# 2. Emulador exclusivo
& (Join-Path $root 'scripts\emulador.ps1') -Accion Iniciar

# 3. APK
if (-not $SinCompilar -or -not (Test-Path $apk)) {
    Log 'Compilando la app (APK de depuracion, punto de entrada normal; puede tardar unos minutos)...'
    Push-Location (Join-Path $root 'mobile')
    flutter build apk --debug -t lib/main.dart
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw 'flutter build apk fallo.' }
    Pop-Location
}

# 4. Instalar y abrir (solo en el emulador exclusivo)
Log 'Instalando la app en el emulador de AulaCheck...'
& $adb -s $serial install -r $apk | Select-Object -Last 1
& $adb -s $serial shell pm clear com.aulacheck.aulacheck | Out-Null
& $adb -s $serial shell monkey -p com.aulacheck.aulacheck -c android.intent.category.LAUNCHER 1 2>&1 | Out-Null

Log 'LISTO. La app esta abierta en el login del emulador.'
Write-Host ''
Write-Host 'Usuarios de demostracion (la contrasena esta en database\seed\README.md):'
Write-Host '  Administrador: admin@demo.aulacheck.test'
Write-Host '  Docente:       docente01@demo.aulacheck.test (PM1, BD1)  |  docente02@demo.aulacheck.test (IS1, RED)'
Write-Host '  Estudiante:    estudiante01@demo.aulacheck.test (PM1, BD1, IS1)'
