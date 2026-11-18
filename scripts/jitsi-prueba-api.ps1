# Prueba de HUMO del entorno Jitsi (API 5280, base AulaCheckJitsi): roles, estados y autenticidad del webhook.
# Usa las cuentas de feria (contrasena leida de .tools\feria-credenciales.txt, nunca se imprime). Mensajes en ASCII.
# Los eventos del webhook que firma esta prueba son SINTETICOS (solo para validar la tuberia); la demostracion usa JaaS real.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = 'http://127.0.0.1:5280'
$cred = (Get-Content (Join-Path $root '.tools\feria-credenciales.txt') | Where-Object { $_ -like 'Contrasena*' } | Select-Object -First 1)
$pass = ($cred -split ':', 2)[1].Trim()
$cfg = Get-Content (Join-Path $root 'backend\src\AulaCheck.Api\appsettings.Jitsi.local.json') -Raw | ConvertFrom-Json
$fallos = 0
function Check([string]$n, [bool]$c) { if ($c) { Write-Host "  PASS  $n" } else { Write-Host "  FAIL  $n"; $script:fallos++ } }
function Llamar([string]$m, [string]$ruta, $cuerpo, [string]$token, [hashtable]$cab) {
    $h = @{}; if ($token) { $h['Authorization'] = "Bearer $token" }; if ($cab) { $cab.Keys | ForEach-Object { $h[$_] = $cab[$_] } }
    try {
        $p = @{ Uri = "$base$ruta"; Method = $m; Headers = $h; UseBasicParsing = $true }
        if ($null -ne $cuerpo) { $p.Body = $(if ($cuerpo -is [string]) { $cuerpo } else { $cuerpo | ConvertTo-Json -Depth 5 }); $p.ContentType = 'application/json' }
        $r = Invoke-WebRequest @p
        [pscustomobject]@{ Codigo = [int]$r.StatusCode; Json = $(if ($r.Content) { $r.Content | ConvertFrom-Json } else { $null }); Texto = $r.Content }
    } catch {
        $c = [int]$_.Exception.Response.StatusCode
        $t = ''; try { $sr = New-Object IO.StreamReader($_.Exception.Response.GetResponseStream()); $t = $sr.ReadToEnd() } catch { }
        [pscustomobject]@{ Codigo = $c; Json = $null; Texto = $t }
    }
}
function Entrar([string]$correo) { (Llamar 'POST' '/api/auth/login' @{ email = $correo; password = $pass } $null $null).Json.accessToken }

$dom = '@demo.aulacheck.test'
$tDoc = Entrar "docente01$dom"; $tDoc2 = Entrar "docente02$dom"; $tAdm = Entrar "admin$dom"
Check 'Login docente, docente2 y admin' ($tDoc -and $tDoc2 -and $tAdm)

# Asignatura de docente01 y un estudiante matriculado en ella.
$asig = (Llamar 'GET' '/api/asignaturas?tamano=50' $null $tDoc $null).Json.items
$est = $null; $asigId = 0
foreach ($a in $asig) {
    foreach ($i in 1..8) {
        $t = Entrar ("estudiante{0:00}$dom" -f $i)
        $m = Llamar 'GET' '/api/estudiantes/me/matriculas' $null $t $null
        if ($m.Texto -match "`"asignaturaId`":$($a.id)\b|`"id`":$($a.id)\b") { $est = $i; $tEst = $t; $asigId = $a.id; break }
    }
    if ($est) { break }
}
Check "Hay una asignatura de docente01 con un estudiante matriculado (asig $asigId, estudiante$est)" ($est -ne $null)
$otro = 1..8 | Where-Object { $_ -ne $est } | ForEach-Object { $t = Entrar ("estudiante{0:00}$dom" -f $_); $m = Llamar 'GET' '/api/estudiantes/me/matriculas' $null $t $null; if ($m.Texto -notmatch "`"id`":$asigId\b|`"asignaturaId`":$asigId\b") { [pscustomobject]@{ I = $_; T = $t } } } | Select-Object -First 1
if ($otro) { Write-Host "  (estudiante ajeno a la asignatura: estudiante$($otro.I))" }

# Sesion programada a 10 min.
$ini = [DateTime]::UtcNow.AddMinutes(10); $fin = $ini.AddMinutes(60)
$s = Llamar 'POST' "/api/asignaturas/$asigId/sesiones" @{ titulo = '[PRUEBA-JITSI] sesion tecnica'; inicioProgramadoUtc = $ini.ToString('o'); finProgramadoUtc = $fin.ToString('o') } $tDoc $null
Check 'Docente crea la sesion (201)' ($s.Codigo -eq 201)
$sid = $s.Json.id
$r = Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi" $null $tEst $null
Check 'Estudiante no puede crear la reunion (403)' ($r.Codigo -eq 403)
$r = Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi" $null $tDoc2 $null
Check 'Docente de otra asignatura no puede crearla (404)' ($r.Codigo -eq 404)
$r = Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi" $null $tDoc $null
Check 'Docente crea la reunion Jitsi (201, no simulada)' ($r.Codigo -eq 201 -and $r.Json.proveedor -eq 'JitsiJaaS' -and $r.Json.simulada -eq $false)
$sala = $r.Json.idReunionExterna
Check 'Segunda reunion en la misma sesion: 409' ((Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi" $null $tDoc $null).Codigo -eq 409)

$u = Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $tDoc $null
Check 'Docente obtiene su enlace de moderador (JWT de 3 partes)' ($u.Codigo -eq 200 -and $u.Json.moderador -eq $true -and (($u.Json.url -split 'jwt=')[1].Split('.').Count -eq 3) -and $u.Json.url -like "https://8x8.vc/*/$sala*")
Check 'Estudiante antes de iniciar: 422' ((Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $tEst $null).Codigo -eq 422)
Check 'Admin no entra como participante (403)' ((Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $tAdm $null).Codigo -eq 403)
Check 'Docente de otra asignatura: 404' ((Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $tDoc2 $null).Codigo -eq 404)
Check 'Sin token: 401' ((Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $null $null).Codigo -eq 401)

$it = Llamar 'POST' "/api/sesiones/$sid/iniciar" $null $tDoc $null
Write-Host "  (iniciar sesion: HTTP $($it.Codigo))"
if ($it.Codigo -eq 200) {
    $e = Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $tEst $null
    Check 'Estudiante matriculado, sesion en curso: enlace sin moderador' ($e.Codigo -eq 200 -and $e.Json.moderador -eq $false)
    if ($otro) { Check 'Estudiante ajeno a la asignatura: 404' ((Llamar 'POST' "/api/sesiones/$sid/reunion/jitsi/unirse" $null $otro.T $null).Codigo -eq 404) }
    $l = Llamar 'GET' '/api/estudiantes/me/sesiones-en-curso' $null $tEst $null
    Check 'Estudiante ve la sesion en curso en su lista' ($l.Codigo -eq 200 -and (@($l.Json | Where-Object { $_.sesionId -eq $sid }).Count -eq 1))
    Check 'Docente no puede usar la lista de estudiante (403)' ((Llamar 'GET' '/api/estudiantes/me/sesiones-en-curso' $null $tDoc $null).Codigo -eq 403)
}

# Webhook: autenticidad.
$ahora = [DateTimeOffset]::UtcNow
function Firmar([string]$body, [long]$t) {
    $h = New-Object System.Security.Cryptography.HMACSHA256 (, [Text.Encoding]::UTF8.GetBytes($cfg.Jitsi.WebhookSecret))
    "t=$t,v1=" + [Convert]::ToBase64String($h.ComputeHash([Text.Encoding]::UTF8.GetBytes("$t.$body")))
}
$cuerpo = '{"idempotencyKey":"prueba-' + [guid]::NewGuid().ToString('N') + '","eventType":"PARTICIPANT_JOINED","fqn":"' + $cfg.Jitsi.AppId + '/' + $sala + '","timestamp":' + $ahora.ToUnixTimeMilliseconds() + ',"data":{"id":"est-x","name":"Prueba","email":"estudiante' + ('{0:00}' -f $est) + $dom + '","participantId":"prueba-p1"}}'
$t = $ahora.ToUnixTimeSeconds()
Check 'Webhook sin firma: 401' ((Llamar 'POST' '/api/webhooks/jaas' $cuerpo $null @{ Authorization = $cfg.Jitsi.WebhookAuthorization }).Codigo -eq 401)
Check 'Webhook con firma valida pero sin Authorization: 401' ((Llamar 'POST' '/api/webhooks/jaas' $cuerpo $null @{ 'X-Jaas-Signature' = (Firmar $cuerpo $t) }).Codigo -eq 401)
Check 'Webhook con Authorization incorrecta: 401' ((Llamar 'POST' '/api/webhooks/jaas' $cuerpo $null @{ Authorization = 'Bearer otro'; 'X-Jaas-Signature' = (Firmar $cuerpo $t) }).Codigo -eq 401)
Check 'Webhook con firma antigua: 401' ((Llamar 'POST' '/api/webhooks/jaas' $cuerpo $null @{ Authorization = $cfg.Jitsi.WebhookAuthorization; 'X-Jaas-Signature' = (Firmar $cuerpo ($t - 7200)) }).Codigo -eq 401)
if ($it.Codigo -eq 200) {
    $ok = Llamar 'POST' '/api/webhooks/jaas' $cuerpo $null @{ Authorization = $cfg.Jitsi.WebhookAuthorization; 'X-Jaas-Signature' = (Firmar $cuerpo $t) }
    Check 'Webhook autentico: 200' ($ok.Codigo -eq 200)
    $dup = Llamar 'POST' '/api/webhooks/jaas' $cuerpo $null @{ Authorization = $cfg.Jitsi.WebhookAuthorization; 'X-Jaas-Signature' = (Firmar $cuerpo $t) }
    Check 'Webhook repetido: 200 (idempotente)' ($dup.Codigo -eq 200)
    $p = Llamar 'GET' "/api/sesiones/$sid/participaciones" $null $tDoc $null
    Check 'La entrada quedo registrada y asociada al estudiante por su correo' ($p.Codigo -eq 200 -and $p.Texto -match 'estudiante')
    $ev = Llamar 'GET' "/api/sesiones/$sid/linea-tiempo" $null $tDoc $null
    Check 'La linea de tiempo tiene un solo evento (sin duplicados)' ($ev.Codigo -eq 200 -and (@($ev.Json).Count -eq 1))
}
Write-Host "sesion de prueba id=$sid (se finaliza al terminar)"
$c = Llamar 'POST' "/api/sesiones/$sid/finalizar" $null $tDoc $null
Write-Host "  (finalizar: HTTP $($c.Codigo))"
Write-Host ''
if ($fallos -eq 0) { Write-Host 'PRUEBA DE HUMO JITSI: todo correcto.' } else { Write-Host "PRUEBA DE HUMO JITSI: $fallos fallo(s)." }
