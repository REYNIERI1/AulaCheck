-- Huella de SOLO LECTURA de los datos de AulaCheckDB: filas y checksum por tabla.
-- Sirve para demostrar que una migración no altera los datos existentes.
-- En Usuarios se excluyen las columnas que cambian por el uso normal (UltimoAccesoUtc, las de bloqueo de la Fase 3
-- y SelloSeguridad de la Fase 4).
-- En Asignaturas y SesionesClase se listan las columnas anteriores a la Fase 6 (en su orden de tabla). Antes de la
-- migración Fase6SesionesYAuditoria esa lista equivale exactamente a BINARY_CHECKSUM(*) (verificado), así que la huella
-- sigue siendo comparable con las capturas previas. Las columnas nuevas de la Fase 6 se verifican aparte.
-- Igual en EventosParticipante con las columnas anteriores a la Fase 7 (Resultado y Anomalia, de
-- Fase7IngestaZoom, se verifican aparte en verificar-estructura.sql).
USE AulaCheckDB;
SET NOCOUNT ON;
IF DB_NAME() <> N'AulaCheckDB' BEGIN RAISERROR(N'ABORTADO: el contexto no es AulaCheckDB.', 16, 1); RETURN; END

SELECT 'seguridad.Usuarios' AS tabla, COUNT(*) AS filas,
       CHECKSUM_AGG(CHECKSUM(Id, Email, PasswordHash, NombreCompleto, Rol, Activo, CreadoEnUtc)) AS huella
FROM seguridad.Usuarios WHERE Id IN (SELECT Id FROM seguridad.Usuarios WHERE Email NOT LIKE N'admin%')
UNION ALL SELECT 'academico.Docentes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Docentes
UNION ALL SELECT 'academico.Estudiantes', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Estudiantes
UNION ALL SELECT 'academico.Asignaturas', COUNT(*),
       CHECKSUM_AGG(BINARY_CHECKSUM(Id, Codigo, Nombre, Seccion, Periodo, DocenteId, Activa)) FROM academico.Asignaturas
UNION ALL SELECT 'academico.Matriculas', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Matriculas
UNION ALL SELECT 'academico.SesionesClase', COUNT(*),
       CHECKSUM_AGG(BINARY_CHECKSUM(Id, AsignaturaId, Titulo, InicioProgramadoUtc, FinProgramadoUtc, InicioRealUtc, FinRealUtc,
                                    Estado, ToleranciaMinutos, PorcentajeMinimo)) FROM academico.SesionesClase
UNION ALL SELECT 'academico.Participaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Participaciones
UNION ALL SELECT 'academico.Asistencias', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.Asistencias
UNION ALL SELECT 'academico.AjustesAsistencia', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.AjustesAsistencia
UNION ALL SELECT 'integracion.VinculosExternos', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.VinculosExternos
UNION ALL SELECT 'integracion.ReunionesVirtuales', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.ReunionesVirtuales
UNION ALL SELECT 'integracion.EventosParticipante', COUNT(*),
       CHECKSUM_AGG(BINARY_CHECKSUM(Id, ReunionVirtualId, IdParticipanteExterno, NombreMostrado, Email, TipoEvento, OcurridoEnUtc,
                                    RecibidoEnUtc, ClaveIdempotencia, EstudianteId, ProcesadoEnUtc)) FROM integracion.EventosParticipante
UNION ALL SELECT 'integracion.Sincronizaciones', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.Sincronizaciones
ORDER BY tabla;

-- Fase 4: seguridad.TokensRevocados (en una consulta aparte porque la tabla no existe antes de Fase4SesionesYRevocacion).
-- La expresión de Usuarios NO incluye SelloSeguridad: cambia legítimamente con "cerrar todas las sesiones".
IF OBJECT_ID(N'seguridad.TokensRevocados') IS NOT NULL
    EXEC (N'SELECT ''seguridad.TokensRevocados'' AS tabla, COUNT(*) AS filas, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS huella
          FROM seguridad.TokensRevocados;');
ELSE
    SELECT 'seguridad.TokensRevocados' AS tabla, CAST(NULL AS int) AS filas, CAST(NULL AS int) AS huella; -- tabla aún no creada

-- Fase 6: academico.AuditoriaSesiones (consulta aparte porque la tabla no existe antes de Fase6SesionesYAuditoria).
IF OBJECT_ID(N'academico.AuditoriaSesiones') IS NOT NULL
    EXEC (N'SELECT ''academico.AuditoriaSesiones'' AS tabla, COUNT(*) AS filas, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS huella
          FROM academico.AuditoriaSesiones;');
ELSE
    SELECT 'academico.AuditoriaSesiones' AS tabla, CAST(NULL AS int) AS filas, CAST(NULL AS int) AS huella; -- tabla aún no creada

-- Fase 7: integracion.VinculosParticipante (consulta aparte porque la tabla no existe antes de Fase7IngestaZoom).
IF OBJECT_ID(N'integracion.VinculosParticipante') IS NOT NULL
    EXEC (N'SELECT ''integracion.VinculosParticipante'' AS tabla, COUNT(*) AS filas, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS huella
          FROM integracion.VinculosParticipante;');
ELSE
    SELECT 'integracion.VinculosParticipante' AS tabla, CAST(NULL AS int) AS filas, CAST(NULL AS int) AS huella; -- tabla aún no creada
