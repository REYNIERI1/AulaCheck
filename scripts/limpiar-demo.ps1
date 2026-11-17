# Elimina SOLO las clases de demostracion creadas por scripts\preparar-demo.ps1 (y sus datos dependientes)
# de AulaCheckDB. No toca las 2 sesiones originales (Id 1 y 2), ni estudiantes, matriculas ni usuarios.
# Uso: scripts\limpiar-demo.ps1 -WhatIf   (solo muestra cuantas filas afectaria)
#      scripts\limpiar-demo.ps1           (borra)
# Mensajes en ASCII (PowerShell 5.1).
param(
    [string]$Titulo = '[DEMO] Clase de demostracion',
    [switch]$WhatIf
)
$ErrorActionPreference = 'Stop'

function Sql($q) {
    $r = sqlcmd -S . -E -C -l 120 -d AulaCheckDB -W -h -1 -b -Q "SET NOCOUNT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; $q"
    if ($LASTEXITCODE -ne 0) { throw 'sqlcmd fallo. Verifique que SQL Server este en ejecucion.' }
    ($r -join ' ')
}

# Seguridad: solo AulaCheckDB.
$db = Sql 'SELECT DB_NAME();'
if ($db -ne 'AulaCheckDB') { throw "Base inesperada: $db" }

$patron = ($Titulo -replace "'", "''") -replace '\[', '[[]'
$ids = "SELECT Id FROM academico.SesionesClase WHERE Id > 2 AND Titulo LIKE N'$patron%'"
$cuenta = Sql "SELECT CONCAT('sesiones=',(SELECT COUNT(*) FROM ($ids) x),' asistencias=',(SELECT COUNT(*) FROM academico.Asistencias WHERE SesionClaseId IN ($ids)),' participaciones=',(SELECT COUNT(*) FROM academico.Participaciones WHERE SesionClaseId IN ($ids)),' auditoria=',(SELECT COUNT(*) FROM academico.AuditoriaSesiones WHERE SesionClaseId IN ($ids)));"
Write-Host "Se borraria: $cuenta"
if ($WhatIf) { Write-Host 'WhatIf: no se borro nada.'; return }

$q = @"
SET XACT_ABORT ON; BEGIN TRAN;
DECLARE @s TABLE(Id int); INSERT @s $ids;
DECLARE @r TABLE(Id int); INSERT @r SELECT r.Id FROM integracion.ReunionesVirtuales r JOIN @s s ON s.Id = r.SesionClaseId;
DELETE j FROM academico.AjustesAsistencia j JOIN academico.Asistencias a ON a.Id = j.AsistenciaId JOIN @s s ON s.Id = a.SesionClaseId;
DELETE a FROM academico.Asistencias a JOIN @s s ON s.Id = a.SesionClaseId;
DELETE v FROM integracion.VinculosParticipante v JOIN @r r ON r.Id = v.ReunionVirtualId;
DELETE e FROM integracion.EventosParticipante e JOIN @r r ON r.Id = e.ReunionVirtualId;
DELETE x FROM integracion.ReunionesVirtuales x JOIN @r r ON r.Id = x.Id;
DELETE p FROM academico.Participaciones p JOIN @s s ON s.Id = p.SesionClaseId;
DELETE a FROM academico.AuditoriaSesiones a JOIN @s s ON s.Id = a.SesionClaseId;
DELETE c FROM academico.SesionesClase c JOIN @s s ON s.Id = c.Id;
COMMIT;
SELECT CONCAT('Quedan: sesiones=',(SELECT COUNT(*) FROM academico.SesionesClase),' asistencias=',(SELECT COUNT(*) FROM academico.Asistencias),' eventos=',(SELECT COUNT(*) FROM integracion.EventosParticipante),' participaciones=',(SELECT COUNT(*) FROM academico.Participaciones));
"@
Write-Host (Sql $q)
Write-Host 'Limpieza terminada (las 2 sesiones originales se conservan).'
