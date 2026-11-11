USE AulaCheckDB;
GO
-- =============================================================================
-- AulaCheck - Verificación de estructura y datos demo. SOLO LECTURA.
-- Solo consulta vistas de catálogo y hace SELECT COUNT; no modifica nada.
-- Uso: sqlcmd -S . -E -d AulaCheckDB -i database\verificacion\verificar-estructura.sql
-- =============================================================================
SET NOCOUNT ON;

IF DB_NAME() <> N'AulaCheckDB'
BEGIN
    RAISERROR(N'ABORTADO: el contexto no es AulaCheckDB.', 16, 1);
    SET NOEXEC ON;
END;
GO

PRINT N'== Migraciones aplicadas ==';
IF OBJECT_ID(N'dbo.__EFMigrationsHistory') IS NOT NULL
    SELECT MigrationId, ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
GO

PRINT N'== Tablas por esquema ==';
SELECT s.name AS Esquema, t.name AS Tabla,
       (SELECT SUM(p.rows) FROM sys.partitions p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) AS Filas
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name IN (N'seguridad', N'academico', N'integracion')
ORDER BY s.name, t.name;
GO

PRINT N'== Columnas (tipo, longitud, nulabilidad, default) ==';
SELECT s.name AS Esquema, t.name AS Tabla, c.name AS Columna, ty.name AS Tipo,
       CASE WHEN ty.name IN (N'nvarchar', N'nchar') AND c.max_length > 0 THEN c.max_length / 2
            WHEN c.max_length = -1 THEN -1 ELSE NULL END AS Longitud,
       CASE WHEN ty.name = N'decimal' THEN CONCAT(c.precision, N',', c.scale) END AS Precision,
       c.is_nullable AS Nulable, c.is_identity AS Identidad, dc.definition AS DefaultSql
FROM sys.columns c
JOIN sys.tables t ON t.object_id = c.object_id
JOIN sys.schemas s ON s.schema_id = t.schema_id
JOIN sys.types ty ON ty.user_type_id = c.user_type_id
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
WHERE s.name IN (N'seguridad', N'academico', N'integracion')
ORDER BY s.name, t.name, c.column_id;
GO

PRINT N'== Claves foráneas (comportamiento de borrado) ==';
SELECT fk.name AS FK,
       OBJECT_SCHEMA_NAME(fk.parent_object_id) + N'.' + OBJECT_NAME(fk.parent_object_id) AS TablaHija,
       COL_NAME(fkc.parent_object_id, fkc.parent_column_id) AS Columna,
       OBJECT_SCHEMA_NAME(fk.referenced_object_id) + N'.' + OBJECT_NAME(fk.referenced_object_id) AS TablaPadre,
       fk.delete_referential_action_desc AS AlBorrar
FROM sys.foreign_keys fk
JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
WHERE OBJECT_SCHEMA_NAME(fk.parent_object_id) IN (N'seguridad', N'academico', N'integracion')
ORDER BY TablaHija, fk.name;
GO

PRINT N'== Restricciones CHECK ==';
SELECT OBJECT_SCHEMA_NAME(cc.parent_object_id) + N'.' + OBJECT_NAME(cc.parent_object_id) AS Tabla,
       cc.name AS CheckConstraint, cc.definition AS Definicion
FROM sys.check_constraints cc
WHERE OBJECT_SCHEMA_NAME(cc.parent_object_id) IN (N'seguridad', N'academico', N'integracion')
ORDER BY Tabla, cc.name;
GO

PRINT N'== Índices (PK, UNIQUE, filtrados y no únicos) ==';
SELECT OBJECT_SCHEMA_NAME(i.object_id) + N'.' + OBJECT_NAME(i.object_id) AS Tabla,
       i.name AS Indice, i.is_primary_key AS EsPK, i.is_unique AS EsUnico,
       i.is_unique_constraint AS EsUniqueConstraint, i.has_filter AS Filtrado, i.filter_definition AS Filtro,
       STUFF((SELECT N', ' + COL_NAME(ic.object_id, ic.column_id)
              FROM sys.index_columns ic
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
              ORDER BY ic.key_ordinal
              FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') AS Columnas
FROM sys.indexes i
WHERE i.index_id > 0
  AND OBJECT_SCHEMA_NAME(i.object_id) IN (N'seguridad', N'academico', N'integracion')
ORDER BY Tabla, i.is_primary_key DESC, i.name;
GO

PRINT N'== Conteos de datos demo ==';
IF OBJECT_ID(N'seguridad.Usuarios') IS NOT NULL
BEGIN
    SELECT N'Usuarios demo' AS Dato, COUNT(*) AS Total FROM seguridad.Usuarios WHERE Email LIKE N'%@demo.aulacheck.test'
    UNION ALL SELECT N'Usuarios demo con hash PBKDF2 (sin texto plano)', COUNT(*) FROM seguridad.Usuarios
        WHERE Email LIKE N'%@demo.aulacheck.test' AND LEN(PasswordHash) > 40
    UNION ALL SELECT N'Docentes demo', COUNT(*) FROM academico.Docentes WHERE CodigoEmpleado LIKE N'DEMO-D%'
    UNION ALL SELECT N'Estudiantes demo', COUNT(*) FROM academico.Estudiantes WHERE NumeroCuenta LIKE N'DEMO-%'
    UNION ALL SELECT N'Estudiantes demo con usuario', COUNT(*) FROM academico.Estudiantes WHERE NumeroCuenta LIKE N'DEMO-%' AND UsuarioId IS NOT NULL
    UNION ALL SELECT N'Asignaturas demo', COUNT(*) FROM academico.Asignaturas WHERE Seccion = N'DEMO' AND Periodo = N'2026-III'
    UNION ALL SELECT N'Matriculas', COUNT(*) FROM academico.Matriculas
    UNION ALL SELECT N'Sesiones Finalizada', COUNT(*) FROM academico.SesionesClase WHERE Estado = N'Finalizada'
    UNION ALL SELECT N'Sesiones Programada', COUNT(*) FROM academico.SesionesClase WHERE Estado = N'Programada'
    UNION ALL SELECT N'Participaciones', COUNT(*) FROM academico.Participaciones
    UNION ALL SELECT N'Asistencias (debe ser 0)', COUNT(*) FROM academico.Asistencias
    UNION ALL SELECT N'ReunionesVirtuales ZoomSimulator', COUNT(*) FROM integracion.ReunionesVirtuales WHERE Proveedor = N'ZoomSimulator'
    UNION ALL SELECT N'EventosParticipante', COUNT(*) FROM integracion.EventosParticipante
    UNION ALL SELECT N'Eventos sin estudiante identificado', COUNT(*) FROM integracion.EventosParticipante WHERE EstudianteId IS NULL
    UNION ALL SELECT N'VinculosExternos CanvasSimulator', COUNT(*) FROM integracion.VinculosExternos WHERE Proveedor = N'CanvasSimulator';

    PRINT N'== Reingresos en la sesión Finalizada (intervalos por estudiante) ==';
    SELECT e.NumeroCuenta, e.NombreCompleto, COUNT(p.Id) AS Intervalos,
           MIN(p.EntradaUtc) AS PrimeraEntradaUtc, MAX(p.SalidaUtc) AS UltimaSalidaUtc
    FROM academico.SesionesClase s
    JOIN academico.Matriculas m ON m.AsignaturaId = s.AsignaturaId
    JOIN academico.Estudiantes e ON e.Id = m.EstudianteId
    LEFT JOIN academico.Participaciones p ON p.SesionClaseId = s.Id AND p.EstudianteId = e.Id
    WHERE s.Estado = N'Finalizada'
    GROUP BY e.NumeroCuenta, e.NombreCompleto
    ORDER BY e.NumeroCuenta;
END
ELSE
    PRINT N'Las tablas aún no existen (migración no aplicada).';
GO

SET NOEXEC OFF;
GO
