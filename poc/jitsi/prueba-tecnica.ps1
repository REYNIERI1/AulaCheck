# PRUEBA TECNICA del receptor (NO es la demostracion): verifica firma, autorizacion, duplicados, aislamiento del tunel
# y el calculo con el motor de AulaCheck usando eventos SINTETICOS en un modo aparte (claves ficticias, data-selftest).
# No usa JaaS ni credenciales reales. Mensajes en ASCII (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'
$lab = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $lab)
$proj = Join-Path $lab 'Receptor\Receptor.csproj'
$data = Join-Path $lab 'data-selftest'
$port = 5270
$secret = 'whsec_selftest_ficticio'
$authOk = 'Bearer selftest-ficticio'
if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { throw "El puerto $port esta ocupado." }
New-Item -ItemType Directory -Force $data | Out-Null
foreach ($f in 'eventos.jsonl', 'sesion.json') { $p = Join-Path $data $f; if (Test-Path $p) { Remove-Item $p -Force } }

& (Join-Path $root 'scripts\dotnet.ps1') build $proj -c Debug --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Fallo la compilacion del receptor.' }

$env:POC_SELFTEST = '1'
$cmd = "& '$(Join-Path $root 'scripts\dotnet.ps1')' run --project '$proj' -c Debug --no-build --no-launch-profile"
$srv = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $cmd) -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $data 'out.log') -RedirectStandardError (Join-Path $data 'err.log')
Remove-Item Env:\POC_SELFTEST -ErrorAction SilentlyContinue
$fallos = 0
function Check([string]$n, [bool]$c) { if ($c) { Write-Host "  PASS  $n" } else { Write-Host "  FAIL  $n"; $script:fallos++ } }
function Firmar([string]$body, [long]$t) {
    $h = New-Object System.Security.Cryptography.HMACSHA256 (, [Text.Encoding]::UTF8.GetBytes($secret))
    "t=$t,v1=" + [Convert]::ToBase64String($h.ComputeHash([Text.Encoding]::UTF8.GetBytes("$t.$body")))
}
function Enviar([string]$body, [string]$sig, [string]$auth) {
    try {
        $r = Invoke-WebRequest "http://127.0.0.1:$port/webhooks/jaas" -Method Post -Body $body -ContentType 'application/json' -UseBasicParsing `
            -Headers @{ 'X-Jaas-Signature' = $sig; 'Authorization' = $auth }
        [int]$r.StatusCode
    } catch { [int]$_.Exception.Response.StatusCode }
}
try {
    $ok = $false
    for ($i = 0; $i -lt 45 -and -not $ok; $i++) { Start-Sleep -Seconds 2; try { $ok = (Invoke-WebRequest "http://127.0.0.1:$port/health" -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200 } catch { } }
    if (-not $ok) { throw 'El receptor no respondio.' }
    Write-Host 'PRUEBA TECNICA (eventos sinteticos, claves ficticias): no es la demostracion con JaaS real.'
    $h = @{ 'X-Poc' = '1' }
    $s = Invoke-RestMethod "http://127.0.0.1:$port/api/sesion/crear" -Method Post -Headers $h -Body '{}' -ContentType 'application/json'
    $sala = $s.sala
    Check 'JWT: 4 enlaces con token RS256 de 3 partes' (($s.enlaces | Where-Object { ($_.url -split 'jwt=')[1].Split('.').Count -eq 3 }).Count -eq 4)
    $null = Invoke-RestMethod "http://127.0.0.1:$port/api/sesion/iniciar" -Method Post -Headers $h -Body '{"toleranciaMin":5,"minimoPct":50}' -ContentType 'application/json'
    $t0 = [DateTimeOffset]::UtcNow
    $ms = { param($seg) $t0.AddSeconds($seg).ToUnixTimeMilliseconds() }
    $fqn = "vpaas-magic-cookie-selftest/$sala"
    $n = 0
    function Evento([string]$tipo, [long]$ts, [string]$uid, [string]$nombre, [string]$pid_) {
        $script:n++
        $d = if ($uid) { "`"id`":`"$uid`"," } else { '' }
        "{`"idempotencyKey`":`"k$script:n`",`"eventType`":`"$tipo`",`"sessionId`":`"s1`",`"fqn`":`"$fqn`",`"timestamp`":$ts,`"data`":{$d`"name`":`"$nombre`",`"participantId`":`"$pid_`"}}"
    }
    $lote = @(
        (Evento 'PARTICIPANT_JOINED' (& $ms 0) 'doc-001' 'Docente Demo' 'pd'),
        (Evento 'PARTICIPANT_JOINED' (& $ms 1) 'est-001' 'Ana POC' 'p1'),
        (Evento 'PARTICIPANT_JOINED' (& $ms 3) 'est-002' 'Beto POC' 'p2'),
        (Evento 'PARTICIPANT_LEFT' (& $ms 7) 'est-002' 'Beto POC' 'p2'),
        (Evento 'PARTICIPANT_JOINED' (& $ms 8) 'est-002' 'Beto POC' 'p2b'),
        (Evento 'PARTICIPANT_JOINED' (& $ms 2) '' 'Invitado sin JWT' 'px')
    )
    $t = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $codigos = $lote | ForEach-Object { Enviar $_ (Firmar $_ $t) $authOk }
    Check 'Webhook firmado y autorizado: 200' (($codigos | Where-Object { $_ -eq 200 }).Count -eq $lote.Count)
    Check 'Duplicado (misma idempotencyKey): 200 y no se guarda' ((Enviar $lote[1] (Firmar $lote[1] $t) $authOk) -eq 200)
    Check 'Firma invalida: 401' ((Enviar $lote[0] "t=$t,v1=AAAA" $authOk) -eq 401)
    Check 'Sin cabecera de firma: 401' ((Enviar $lote[0] '' $authOk) -eq 401)
    Check 'Authorization incorrecta: 401' ((Enviar $lote[0] (Firmar $lote[0] $t) 'Bearer otro') -eq 401)
    Check 'Firma con marca de tiempo antigua: 401' ((Enviar $lote[0] (Firmar $lote[0] ($t - 7200)) $authOk) -eq 401)
    try { $c = (Invoke-WebRequest "http://127.0.0.1:$port/api/resultado" -UseBasicParsing -Headers @{ 'CF-Connecting-IP' = '203.0.113.9' }).StatusCode } catch { $c = [int]$_.Exception.Response.StatusCode }
    Check 'Por el tunel (CF-Connecting-IP) el laboratorio responde 404' ($c -eq 404)
    Start-Sleep -Seconds (10 - [int]([DateTimeOffset]::UtcNow - $t0).TotalSeconds + 1)
    $null = Invoke-RestMethod "http://127.0.0.1:$port/api/sesion/finalizar" -Method Post -Headers $h -Body '{}' -ContentType 'application/json'
    $r = Invoke-RestMethod "http://127.0.0.1:$port/api/resultado"
    $a = $r.asistencia | Where-Object { $_.Id -eq 'est-001' }
    $b = $r.asistencia | Where-Object { $_.Id -eq 'est-002' }
    $c3 = $r.asistencia | Where-Object { $_.Id -eq 'est-003' }
    Write-Host ('  Ventana: {0} min' -f $r.ventana.duracionMin)
    foreach ($x in $r.asistencia) { Write-Host ('  {0,-28} {1,-9} {2,6} %  {3,6} min  reconex.={4}  {5}' -f $x.Nombre, $x.estado, $x.porcentaje, $x.minutos, $x.reconexiones, $x.codigo) }
    Check 'est-001 (conexion abierta) Presente' ($a.estado -eq 'Presente')
    Check 'est-002 (reconexion) 1 reconexion y Presente' ($b.estado -eq 'Presente' -and $b.reconexiones -eq 1)
    Check 'est-003 (nunca entro) Ausente' ($c3.estado -eq 'Ausente')
    Check 'Invitado sin JWT en no identificados' (@($r.noIdentificados).Count -eq 1)
    Check 'Se guardaron 6 eventos (sin duplicados ni rechazados)' ((Get-Content (Join-Path $data 'eventos.jsonl')).Count -eq 6)
} finally {
    $kids = Get-CimInstance Win32_Process -Filter "ParentProcessId=$($srv.Id)"
    foreach ($k in $kids) { Get-CimInstance Win32_Process -Filter "ParentProcessId=$($k.ProcessId)" | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }; Stop-Process -Id $k.ProcessId -Force -ErrorAction SilentlyContinue }
    Stop-Process -Id $srv.Id -Force -ErrorAction SilentlyContinue
}
Write-Host ''
if ($fallos -eq 0) { Write-Host 'PRUEBA TECNICA: todo correcto.' } else { Write-Host "PRUEBA TECNICA: $fallos fallo(s)." }
if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { Write-Host 'ATENCION: el puerto 5270 sigue ocupado.' }
