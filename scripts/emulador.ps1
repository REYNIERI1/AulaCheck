# Gestiona el AVD EXCLUSIVO de AulaCheck (AulaCheck_API36) en el puerto 5556.
# Nunca toca el emulador del usuario (Pixel_8_Pro / 5554). Las variables de entorno se fijan solo para este proceso.
# Uso: scripts\emulador.ps1 -Accion Crear|Iniciar|Estado|Detener
param([Parameter(Mandatory)][ValidateSet('Crear', 'Iniciar', 'Estado', 'Detener')][string]$Accion)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
$avdHome = Join-Path $root '.android-avd'
$nombre = 'AulaCheck_API36'
$imagen = 'system-images;android-36;google_apis;x86_64'
$puerto = 5556
$serial = "emulator-$puerto"

$env:ANDROID_AVD_HOME = $avdHome
$env:ANDROID_SDK_ROOT = $sdk
$env:ANDROID_HOME = $sdk
if (-not $env:JAVA_HOME) { $env:JAVA_HOME = 'C:\Program Files\Android\Android Studio\jbr' }
$adb = Join-Path $sdk 'platform-tools\adb.exe'
$emulator = Join-Path $sdk 'emulator\emulator.exe'
$avdmanager = Join-Path $sdk 'cmdline-tools\latest\bin\avdmanager.bat'

function EnEjecucion { [bool](& $adb devices 2>$null | Select-String "^$serial\s+device") }

switch ($Accion) {
    'Crear' {
        if (Test-Path (Join-Path $avdHome "$nombre.ini")) { Write-Host "El AVD $nombre ya existe en $avdHome. No se modifica."; break }
        New-Item -ItemType Directory -Force -Path $avdHome | Out-Null
        Write-Host "Creando $nombre en $avdHome con $imagen ..."
        'no' | & $avdmanager create avd -n $nombre -k $imagen -d pixel_7 -p (Join-Path $avdHome "$nombre.avd")
        if ($LASTEXITCODE -ne 0) { throw 'avdmanager fallo' }
        Write-Host 'AVD creado.'
    }
    'Iniciar' {
        if (EnEjecucion) { Write-Host "$serial ya esta en ejecucion."; break }
        foreach ($p in $puerto, ($puerto + 1)) {
            if (Get-NetTCPConnection -LocalPort $p -State Listen -ErrorAction SilentlyContinue) { throw "El puerto $p esta ocupado. No se inicia." }
        }
        if (-not (Test-Path (Join-Path $avdHome "$nombre.ini"))) { throw "No existe el AVD $nombre. Ejecute primero -Accion Crear." }
        Start-Process -FilePath $emulator -ArgumentList '-avd', $nombre, '-port', $puerto, '-no-snapshot-save', '-no-boot-anim', '-timezone', 'America/Tegucigalpa', '-netdelay', 'none', '-netspeed', 'full' -WindowStyle Normal | Out-Null
        Write-Host "Iniciando $nombre en $serial; esperando el arranque..."
        & $adb -s $serial wait-for-device
        for ($i = 0; $i -lt 180; $i++) {
            if ((& $adb -s $serial shell getprop sys.boot_completed 2>$null) -match '1') { Write-Host "$serial listo."; return }
            Start-Sleep 2
        }
        throw 'El emulador no termino de arrancar en 6 minutos.'
    }
    'Estado' {
        Write-Host "AVD $nombre existe: $(Test-Path (Join-Path $avdHome "$nombre.ini"))"
        Write-Host "$serial en ejecucion: $(EnEjecucion)"
        & $adb devices
    }
    'Detener' {
        if (-not (EnEjecucion)) { Write-Host "$serial no esta en ejecucion."; break }
        & $adb -s $serial emu kill
        Write-Host "$serial detenido (solo el emulador exclusivo de AulaCheck)."
    }
}
