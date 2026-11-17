# Prepara una clase de demostracion PROCESADA en DEMO-IS1 (para mostrar asistencia, dashboard y reportes).
# Requisitos: la API de AulaCheck corriendo en http://localhost:5250 (scripts\run-api.ps1).
# Tarda unos 22 minutos porque la asistencia solo se procesa 15 minutos despues del fin real de la clase
# (regla del contrato). Ejecutelo ANTES de la presentacion. Para borrarla: scripts\limpiar-demo.ps1
# No imprime contrasenas ni tokens. Mensajes en ASCII (PowerShell 5.1).
param(
    [string]$Asignatura = 'DEMO-IS1',
    [string]$Titulo = '[DEMO] Clase de demostracion'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = 'http://localhost:5250'

function Log($s) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss'), $s) }

# Contrasena demo (documentada en database\seed\README.md): se lee del sembrador, nunca se imprime.
$seed = Join-Path $root 'backend\src\AulaCheck.Infrastructure\Persistence\Seed\DemoDataSeeder.cs'
$pwd = ([regex]::Match((Get-Content $seed -Raw), 'DemoPassword\s*=\s*"([^"]+)"')).Groups[1].Value
if (-not $pwd) { throw 'No se pudo leer la contrasena demo.' }

Add-Type -AssemblyName System.Net.Http
$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromSeconds(180)

function Call($method, $path, $tok, $json) {
    $m = New-Object System.Net.Http.HttpRequestMessage((New-Object System.Net.Http.HttpMethod($method)), "$base$path")
    if ($tok) { $m.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $tok) }
    if ($null -ne $json) { $m.Content = New-Object System.Net.Http.StringContent($json, [Text.Encoding]::UTF8, 'application/json') }
    $r = $http.SendAsync($m).Result
    $t = $r.Content.ReadAsStringAsync().Result
    $j = $null
    try { $j = $t | ConvertFrom-Json } catch { }
    [pscustomobject]@{ Code = [int]$r.StatusCode; J = $j }
}
function Login($email) { (Call POST '/api/auth/login' $null (@{ email = $email; password = $pwd } | ConvertTo-Json)).J.accessToken }
function Iso($d) { $d.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') }

try { $h = Call GET '/health' $null $null; if ($h.Code -ne 200) { throw 'health' } }
catch { throw 'La API no responde en http://localhost:5250. Inicie primero scripts\run-api.ps1.' }

$tA = Login 'admin@demo.aulacheck.test'
$tD = Login 'docente02@demo.aulacheck.test'
if (-not $tA -or -not $tD) { throw 'No se pudo iniciar sesion con los usuarios demo (admin/docente02).' }

$asig = (Call GET '/api/asignaturas?tamano=100' $tD $null).J.items | Where-Object { $_.codigo -eq $Asignatura }
if (-not $asig) { throw "La asignatura $Asignatura no pertenece a docente02 o no existe." }
$existente = (Call GET "/api/sesiones?asignaturaId=$($asig.id)&tamano=100" $tD $null).J.items | Where-Object { $_.titulo -eq $Titulo -and $_.estado -ne 'Cancelada' }
if ($existente) { throw "Ya existe una sesion '$Titulo'. Ejecute antes scripts\limpiar-demo.ps1." }

Log 'Preparando la clase de demostracion (tardara unos 22 minutos).'
$ahora = [datetime]::UtcNow
$ini = $ahora.AddMinutes(5).AddSeconds(-$ahora.Second)
$cuerpo = @{ titulo = $Titulo; inicioProgramadoUtc = (Iso $ini); finProgramadoUtc = (Iso $ini.AddMinutes(60)); toleranciaMinutos = 1; porcentajeMinimo = 50 } | ConvertTo-Json
$s = Call POST "/api/asignaturas/$($asig.id)/sesiones" $tD $cuerpo
if ($s.Code -ne 201) { throw "No se pudo crear la sesion (codigo $($s.Code))." }
$sid = $s.J.id
Log "Sesion $sid creada."
[void](Call POST "/api/sesiones/$sid/reunion" $tD '{}')
$i = Call POST "/api/sesiones/$sid/iniciar" $tD $null
if ($i.Code -ne 200) { throw "No se pudo iniciar la sesion (codigo $($i.Code))." }
Log 'Sesion EN CURSO. Esperando 4 minutos de clase simulada...'
Start-Sleep 240
$e = Call POST "/api/sesiones/$sid/simulador/zoom/escenarios/llegada-tarde" $tD '{"modo":"Escalado"}'
if ($e.Code -ne 200) { throw "El escenario de Zoom simulado fallo (codigo $($e.Code))." }
$f = Call POST "/api/sesiones/$sid/finalizar" $tD $null
if ($f.Code -ne 200) { throw "No se pudo finalizar la sesion (codigo $($f.Code))." }
$finReal = ([datetime](Call GET "/api/sesiones/$sid" $tD $null).J.finRealUtc).ToUniversalTime()
$desde = $finReal.AddMinutes(15)
Log ("Sesion FINALIZADA. Se podra procesar a las {0} (hora local)." -f $desde.ToLocalTime().ToString('HH:mm'))
$espera = [int][math]::Ceiling(($desde - [datetime]::UtcNow).TotalSeconds) + 5
if ($espera -gt 0) { Start-Sleep $espera }
$p = Call POST "/api/sesiones/$sid/asistencia/procesar" $tA '{"confirmarSesionCorta":true}'
if ($p.Code -ne 200) { throw "No se pudo procesar la asistencia (codigo $($p.Code))." }
Log 'LISTO: la clase de demostracion esta procesada.'
Log "Resumen: $($p.J.resumen.presentes) presentes, $($p.J.resumen.tardes) tardes, $($p.J.resumen.ausentes) ausentes (total $($p.J.resumen.total))."
