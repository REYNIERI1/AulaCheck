-- Huella de SOLO LECTURA de los datos de AulaCheckDB: filas y checksum por tabla.
-- Sirve para demostrar que una migración no altera los datos existentes.
-- En Usuarios se excluyen las columnas que cambian por el uso normal (UltimoAccesoUtc, las de bloqueo de la Fase 3
-- y SelloSeguridad de la Fase 4).
USE AulaCheckDB;
SET NOCOUNT ON;
IF DB_NAME() <> N'AulaCheckDB' BEGIN RAISERROR(N'ABORTADO: el contexto no es AulaCheckDB.', 16, 1); RETURN; END

SELECT 'seguridad.Usuarios' AS tabla, COUNT(*) AS filas,
       CHECKSUM_AGG(CHECKSUM(Id, Email, PasswordHash, NombreCompleto, Rol, Activo, CreadoEnUtc)) AS huella
FROM seguridad.Usuarios WHERE Id IN (SELECT Id FROM seguridad.Usuarios WHERE Email NOT LIKE N'admin%')
UNION ALL SELECT 'academico.Docentes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Docentes
UNION ALL SELECT 'academico.Estudiantes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Estudiantes
UNION ALL SELECT 'academico.Asignaturas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asignaturas
UNION ALL SELECT 'academico.Matriculas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Matriculas
UNION ALL SELECT 'academico.SesionesClase', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.SesionesClase
UNION ALL SELECT 'academico.Participaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Participaciones
UNION ALL SELECT 'academico.Asistencias', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asistencias
UNION ALL SELECT 'academico.AjustesAsistencia', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.AjustesAsistencia
UNION ALL SELECT 'integracion.VinculosExternos', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.VinculosExternos
UNION ALL SELECT 'integracion.ReunionesVirtuales', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.ReunionesVirtuales
UNION ALL SELECT 'integracion.EventosParticipante', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.EventosParticipante
UNION ALL SELECT 'integracion.Sincronizaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.Sincronizaciones
ORDER BY tabla;

-- Fase 4: seguridad.TokensRevocados (en una consulta aparte porque la tabla no existe antes de Fase4SesionesYRevocacion).
-- La expresión de Usuarios NO incluye SelloSeguridad: cambia legítimamente con "cerrar todas las sesiones".
IF OBJECT_ID(N'seguridad.TokensRevocados') IS NOT NULL
    EXEC (N'SELECT ''seguridad.TokensRevocados'' AS tabla, COUNT(*) AS filas, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS huella
          FROM seguridad.TokensRevocados;');
ELSE
    SELECT 'seguridad.TokensRevocados' AS tabla, CAST(NULL AS int) AS filas, CAST(NULL AS int) AS huella; -- tabla aún no creada
