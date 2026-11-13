USE AulaCheckDB;
GO
-- =============================================================================
-- AulaCheck - Verificación de estructura y datos demo. SOLO LECTURA.
-- Solo consulta vistas de catálogo y hace SELECT COUNT; no modifica nada.
-- Uso: sqlcmd -S . -E -d AulaCheckDB -i database\verificacion\verificar-estructura.sql
-- =============================================================================
SET NOCOUNT ON;
-- Necesario para el método XML .value() de la consulta de índices (sqlcmd lo deja en OFF si no se usa -I).
SET QUOTED_IDENTIFIER ON;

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
       cc.name AS CheckConstraint, cc.definition AS Definicion,
       cc.is_disabled AS Deshabilitado, cc.is_not_trusted AS NoConfiable
FROM sys.check_constraints cc
WHERE OBJECT_SCHEMA_NAME(cc.parent_object_id) IN (N'seguridad', N'academico', N'integracion')
ORDER BY Tabla, cc.name;
GO

-- Fase 3 (D-02): los 9 CHECK de enums deben usar intercalación binaria y rechazar espacios finales.
-- Esperado: Estrictos = 9, NoConfiables = 0.
PRINT N'== CHECK de enums estrictos (Fase 3, D-02) ==';
SELECT COUNT(*) AS ChecksDeEnum,
       SUM(CASE WHEN cc.definition LIKE N'%COLLATE Latin1_General_100_BIN2%' AND cc.definition LIKE N'%datalength%rtrim%' THEN 1 ELSE 0 END) AS Estrictos,
       SUM(CASE WHEN cc.is_not_trusted = 1 OR cc.is_disabled = 1 THEN 1 ELSE 0 END) AS NoConfiables
FROM sys.check_constraints cc
WHERE cc.name IN (N'CK_Usuarios_Rol', N'CK_Matriculas_Estado', N'CK_SesionesClase_Estado', N'CK_Asistencias_Estado',
                  N'CK_AjustesAsistencia_EstadoAnterior', N'CK_AjustesAsistencia_EstadoNuevo',
                  N'CK_VinculosExternos_TipoEntidad', N'CK_EventosParticipante_TipoEvento', N'CK_Sincronizaciones_Resultado');

-- Fase 3: columnas de bloqueo de Usuarios (NULL en Tipo = la migración Fase3SeguridadYRoles no está aplicada).
PRINT N'== Columnas de bloqueo de seguridad.Usuarios (Fase 3) ==';
SELECT v.Columna, TYPE_NAME(c.user_type_id) AS Tipo, c.is_nullable AS Nulable, dc.definition AS DefaultSql
FROM (VALUES (N'IntentosFallidosConsecutivos'), (N'BloqueadoHastaUtc')) v(Columna)
LEFT JOIN sys.columns c ON c.object_id = OBJECT_ID(N'seguridad.Usuarios') AND c.name = v.Columna
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id;
GO

-- Fase 4 (parte A): sello de seguridad y tabla de tokens revocados.
-- Esperado: SelloSeguridad uniqueidentifier NOT NULL DEFAULT (newid()); TokensRevocados con Jti nvarchar(64)
-- NOT NULL y RevocadoEnUtc DEFAULT (sysutcdatetime()). NULL en Tipo = la migración Fase4SesionesYRevocacion no está aplicada.
PRINT N'== Sello de seguridad y TokensRevocados (Fase 4) ==';
SELECT v.Tabla, v.Columna, TYPE_NAME(c.user_type_id) AS Tipo,
       CASE WHEN TYPE_NAME(c.user_type_id) = N'nvarchar' THEN c.max_length / 2 END AS Longitud,
       c.is_nullable AS Nulable, c.is_identity AS Identidad, dc.definition AS DefaultSql
FROM (VALUES (N'seguridad.Usuarios', N'SelloSeguridad', 1),
             (N'seguridad.TokensRevocados', N'Id', 2),
             (N'seguridad.TokensRevocados', N'Jti', 3),
             (N'seguridad.TokensRevocados', N'UsuarioId', 4),
             (N'seguridad.TokensRevocados', N'ExpiraEnUtc', 5),
             (N'seguridad.TokensRevocados', N'RevocadoEnUtc', 6)) v(Tabla, Columna, Orden)
LEFT JOIN sys.columns c ON c.object_id = OBJECT_ID(v.Tabla) AND c.name = v.Columna
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
ORDER BY v.Orden;

-- Esperado: 4 filas presentes (Existe = 1); UX único sobre Jti; IX compuesto (UsuarioId, ExpiraEnUtc);
-- IX sobre ExpiraEnUtc; FK hacia seguridad.Usuarios con NO_ACTION.
PRINT N'== Índices y FK de seguridad.TokensRevocados (Fase 4) ==';
SELECT v.Objeto, v.Esperado,
       CASE WHEN i.name IS NOT NULL OR fk.name IS NOT NULL THEN 1 ELSE 0 END AS Existe,
       i.is_unique AS EsUnico,
       STUFF((SELECT N', ' + COL_NAME(ic.object_id, ic.column_id)
              FROM sys.index_columns ic
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
              ORDER BY ic.key_ordinal
              FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') AS Columnas,
       fk.delete_referential_action_desc AS AlBorrar
FROM (VALUES (N'UX_TokensRevocados_Jti', N'UNIQUE (Jti)'),
             (N'IX_TokensRevocados_UsuarioId_ExpiraEnUtc', N'(UsuarioId, ExpiraEnUtc)'),
             (N'IX_TokensRevocados_ExpiraEnUtc', N'(ExpiraEnUtc)'),
             (N'FK_TokensRevocados_Usuarios_UsuarioId', N'FK -> seguridad.Usuarios, NO_ACTION')) v(Objeto, Esperado)
LEFT JOIN sys.indexes i ON i.object_id = OBJECT_ID(N'seguridad.TokensRevocados') AND i.name = v.Objeto
LEFT JOIN sys.foreign_keys fk ON fk.parent_object_id = OBJECT_ID(N'seguridad.TokensRevocados') AND fk.name = v.Objeto;

-- Esperado: Duplicados = 0 y Nulos = 0 (cada usuario existente recibió un NEWID() distinto).
IF COL_LENGTH(N'seguridad.Usuarios', N'SelloSeguridad') IS NOT NULL
    EXEC (N'SELECT COUNT(*) AS Usuarios, COUNT(DISTINCT SelloSeguridad) AS SellosDistintos,
                 COUNT(*) - COUNT(DISTINCT SelloSeguridad) AS Duplicados,
                 SUM(CASE WHEN SelloSeguridad IS NULL OR SelloSeguridad = ''00000000-0000-0000-0000-000000000000'' THEN 1 ELSE 0 END) AS Nulos
          FROM seguridad.Usuarios;');
GO

-- Fase 6: parámetros de asistencia, sesiones canceladas/recurrentes y auditoría de sesiones.
-- Esperado: 8 columnas presentes (Tipo no NULL); ToleranciaMinutosPredeterminada DEFAULT ((10)),
-- PorcentajeMinimoPredeterminado decimal(5,2) DEFAULT ((75.0)), ParametrosPersonalizados DEFAULT (CONVERT([bit],(0))),
-- SerieId NULL, Detalle nvarchar(4000) NULL. NULL en Tipo = la migración Fase6SesionesYAuditoria no está aplicada.
PRINT N'== Columnas de la Fase 6 ==';
SELECT v.Tabla, v.Columna, TYPE_NAME(c.user_type_id) AS Tipo,
       CASE WHEN TYPE_NAME(c.user_type_id) = N'nvarchar' THEN c.max_length / 2 END AS Longitud,
       CASE WHEN TYPE_NAME(c.user_type_id) = N'decimal' THEN CONCAT(c.precision, N',', c.scale) END AS Precision,
       c.is_nullable AS Nulable, c.is_identity AS Identidad, dc.definition AS DefaultSql
FROM (VALUES (N'academico.Asignaturas', N'ToleranciaMinutosPredeterminada', 1),
             (N'academico.Asignaturas', N'PorcentajeMinimoPredeterminado', 2),
             (N'academico.SesionesClase', N'ParametrosPersonalizados', 3),
             (N'academico.SesionesClase', N'SerieId', 4),
             (N'academico.AuditoriaSesiones', N'Id', 5),
             (N'academico.AuditoriaSesiones', N'Accion', 6),
             (N'academico.AuditoriaSesiones', N'FechaUtc', 7),
             (N'academico.AuditoriaSesiones', N'Detalle', 8)) v(Tabla, Columna, Orden)
LEFT JOIN sys.columns c ON c.object_id = OBJECT_ID(v.Tabla) AND c.name = v.Columna
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
ORDER BY v.Orden;

-- Esperado: 11 filas con Existe = 1 y NoConfiable = 0 (o NULL en índices). CK_SesionesClase_Estado incluye
-- N'Cancelada'; los dos CHECK de enum (Estado y Accion) son estrictos (D-02); UX filtrado WHERE ([Estado]<>N'Cancelada').
PRINT N'== Restricciones e índices de la Fase 6 ==';
SELECT v.Objeto, v.Esperado,
       CASE WHEN i.name IS NOT NULL OR fk.name IS NOT NULL OR cc.name IS NOT NULL THEN 1 ELSE 0 END AS Existe,
       i.is_unique AS EsUnico, i.filter_definition AS Filtro,
       STUFF((SELECT N', ' + COL_NAME(ic.object_id, ic.column_id)
              FROM sys.index_columns ic
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
              ORDER BY ic.key_ordinal
              FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') AS Columnas,
       fk.delete_referential_action_desc AS AlBorrar,
       COALESCE(fk.is_not_trusted, cc.is_not_trusted) AS NoConfiable,
       CASE WHEN cc.name IS NULL THEN NULL
            WHEN v.Objeto IN (N'CK_SesionesClase_Estado', N'CK_AuditoriaSesiones_Accion')
                 THEN CASE WHEN cc.definition LIKE N'%COLLATE Latin1_General_100_BIN2%' AND cc.definition LIKE N'%datalength%rtrim%' THEN 1 ELSE 0 END
       END AS EnumEstricto,
       CASE WHEN v.Objeto = N'CK_SesionesClase_Estado' THEN CASE WHEN cc.definition LIKE N'%N''Cancelada''%' THEN 1 ELSE 0 END END AS IncluyeCancelada
FROM (VALUES (N'academico.Asignaturas', N'CK_Asignaturas_ToleranciaMinutosPredeterminada', N'CHECK 0-60'),
             (N'academico.Asignaturas', N'CK_Asignaturas_PorcentajeMinimoPredeterminado', N'CHECK 0-100'),
             (N'academico.SesionesClase', N'CK_SesionesClase_Estado', N'CHECK enum estricto con Cancelada'),
             (N'academico.SesionesClase', N'IX_SesionesClase_SerieId', N'(SerieId)'),
             (N'academico.SesionesClase', N'UX_SesionesClase_Asignatura_Inicio', N'UNIQUE (AsignaturaId, InicioProgramadoUtc) filtrado'),
             (N'academico.AuditoriaSesiones', N'CK_AuditoriaSesiones_Accion', N'CHECK enum estricto'),
             (N'academico.AuditoriaSesiones', N'FK_AuditoriaSesiones_SesionesClase_SesionClaseId', N'FK -> academico.SesionesClase, NO_ACTION'),
             (N'academico.AuditoriaSesiones', N'FK_AuditoriaSesiones_Usuarios_UsuarioId', N'FK -> seguridad.Usuarios, NO_ACTION'),
             (N'academico.AuditoriaSesiones', N'IX_AuditoriaSesiones_SesionClaseId_FechaUtc', N'(SesionClaseId, FechaUtc)'),
             (N'academico.AuditoriaSesiones', N'IX_AuditoriaSesiones_FechaUtc', N'(FechaUtc)'),
             (N'academico.AuditoriaSesiones', N'IX_AuditoriaSesiones_UsuarioId_FechaUtc', N'(UsuarioId, FechaUtc)')) v(Tabla, Objeto, Esperado)
LEFT JOIN sys.indexes i ON i.object_id = OBJECT_ID(v.Tabla) AND i.name = v.Objeto
LEFT JOIN sys.foreign_keys fk ON fk.parent_object_id = OBJECT_ID(v.Tabla) AND fk.name = v.Objeto
LEFT JOIN sys.check_constraints cc ON cc.parent_object_id = OBJECT_ID(v.Tabla) AND cc.name = v.Objeto;

-- Esperado tras la migración: FueraDeDefault = 0 en ambas filas (asignaturas con 10/75 y sesiones previas con
-- ParametrosPersonalizados = 0 y SerieId NULL), mientras no se creen datos nuevos de la Fase 6.
IF COL_LENGTH(N'academico.SesionesClase', N'ParametrosPersonalizados') IS NOT NULL
    EXEC (N'SELECT N''Asignaturas'' AS Tabla, COUNT(*) AS Filas,
                 SUM(CASE WHEN ToleranciaMinutosPredeterminada <> 10 OR PorcentajeMinimoPredeterminado <> 75 THEN 1 ELSE 0 END) AS FueraDeDefault
          FROM academico.Asignaturas
          UNION ALL
          SELECT N''SesionesClase'', COUNT(*),
                 SUM(CASE WHEN ParametrosPersonalizados <> 0 OR SerieId IS NOT NULL THEN 1 ELSE 0 END)
          FROM academico.SesionesClase;');
GO

-- Fase 7: ingesta de eventos de ZoomSimulator (SIMULADO), resultado/anomalía de eventos, vínculos manuales y
-- ampliación de AuditoriaSesiones.Accion. Esperado: 9 columnas presentes (Tipo no NULL); Resultado nvarchar(20)
-- NOT NULL DEFAULT (N'Aceptado'); Anomalia nvarchar(40) NULL; Accion nvarchar(30) NOT NULL.
-- NULL en Tipo = la migración Fase7IngestaZoom no está aplicada.
PRINT N'== Columnas de la Fase 7 ==';
SELECT v.Tabla, v.Columna, TYPE_NAME(c.user_type_id) AS Tipo,
       CASE WHEN TYPE_NAME(c.user_type_id) = N'nvarchar' THEN c.max_length / 2 END AS Longitud,
       c.is_nullable AS Nulable, c.is_identity AS Identidad, dc.definition AS DefaultSql
FROM (VALUES (N'integracion.EventosParticipante', N'Resultado', 1),
             (N'integracion.EventosParticipante', N'Anomalia', 2),
             (N'academico.AuditoriaSesiones', N'Accion', 3),
             (N'integracion.VinculosParticipante', N'Id', 4),
             (N'integracion.VinculosParticipante', N'ReunionVirtualId', 5),
             (N'integracion.VinculosParticipante', N'IdParticipanteExterno', 6),
             (N'integracion.VinculosParticipante', N'EstudianteId', 7),
             (N'integracion.VinculosParticipante', N'UsuarioId', 8),
             (N'integracion.VinculosParticipante', N'FechaUtc', 9)) v(Tabla, Columna, Orden)
LEFT JOIN sys.columns c ON c.object_id = OBJECT_ID(v.Tabla) AND c.name = v.Columna
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
ORDER BY v.Orden;

-- Esperado: 11 filas con Existe = 1 y NoConfiable = 0 (o NULL en índices); los tres CHECK son estrictos (D-02);
-- CK_AuditoriaSesiones_Accion incluye N'ParticipanteVinculado'; CK_EventosParticipante_Anomalia tiene los 8 códigos;
-- UX_VinculosParticipante_Reunion_Participante es único; las tres FK de VinculosParticipante son NO_ACTION.
PRINT N'== Restricciones e índices de la Fase 7 ==';
SELECT v.Objeto, v.Esperado,
       CASE WHEN i.name IS NOT NULL OR fk.name IS NOT NULL OR cc.name IS NOT NULL THEN 1 ELSE 0 END AS Existe,
       i.is_unique AS EsUnico,
       STUFF((SELECT N', ' + COL_NAME(ic.object_id, ic.column_id)
              FROM sys.index_columns ic
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
              ORDER BY ic.key_ordinal
              FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') AS Columnas,
       fk.delete_referential_action_desc AS AlBorrar,
       COALESCE(fk.is_not_trusted, cc.is_not_trusted) AS NoConfiable,
       CASE WHEN cc.name IS NULL THEN NULL
            WHEN cc.definition LIKE N'%COLLATE Latin1_General_100_BIN2%' AND cc.definition LIKE N'%datalength%rtrim%' THEN 1 ELSE 0
       END AS EnumEstricto,
       CASE WHEN v.Objeto = N'CK_AuditoriaSesiones_Accion'
                 THEN CASE WHEN cc.definition LIKE N'%N''ParticipanteVinculado''%' THEN 1 ELSE 0 END
            WHEN v.Objeto = N'CK_EventosParticipante_Anomalia'
                 THEN CASE WHEN cc.definition LIKE N'%N''INGRESO_REPETIDO''%' AND cc.definition LIKE N'%N''SALIDA_SIN_ENTRADA''%'
                            AND cc.definition LIKE N'%N''AJUSTADO_AL_INICIO''%' AND cc.definition LIKE N'%N''AJUSTADO_AL_FIN''%'
                            AND cc.definition LIKE N'%N''EVENTO_TARDIO''%' AND cc.definition LIKE N'%N''EVENTO_FUTURO''%'
                            AND cc.definition LIKE N'%N''FUERA_DE_HORARIO''%' AND cc.definition LIKE N'%N''ASISTENCIA_PROCESADA''%'
                           THEN 1 ELSE 0 END
            WHEN v.Objeto = N'CK_EventosParticipante_Resultado'
                 THEN CASE WHEN cc.definition LIKE N'%N''Aceptado''%' AND cc.definition LIKE N'%N''Rechazado''%' THEN 1 ELSE 0 END
       END AS ValoresCompletos
FROM (VALUES (N'integracion.EventosParticipante', N'CK_EventosParticipante_Resultado', N'CHECK enum estricto (Aceptado, Rechazado)'),
             (N'integracion.EventosParticipante', N'CK_EventosParticipante_Anomalia', N'CHECK estricto de 8 códigos, NULL válido'),
             (N'integracion.EventosParticipante', N'IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno', N'(ReunionVirtualId, IdParticipanteExterno)'),
             (N'academico.AuditoriaSesiones', N'CK_AuditoriaSesiones_Accion', N'CHECK enum estricto con ParticipanteVinculado'),
             (N'integracion.VinculosParticipante', N'PK_VinculosParticipante', N'PK (Id)'),
             (N'integracion.VinculosParticipante', N'UX_VinculosParticipante_Reunion_Participante', N'UNIQUE (ReunionVirtualId, IdParticipanteExterno)'),
             (N'integracion.VinculosParticipante', N'IX_VinculosParticipante_EstudianteId', N'(EstudianteId)'),
             (N'integracion.VinculosParticipante', N'IX_VinculosParticipante_UsuarioId', N'(UsuarioId)'),
             (N'integracion.VinculosParticipante', N'FK_VinculosParticipante_ReunionesVirtuales_ReunionVirtualId', N'FK -> integracion.ReunionesVirtuales, NO_ACTION'),
             (N'integracion.VinculosParticipante', N'FK_VinculosParticipante_Estudiantes_EstudianteId', N'FK -> academico.Estudiantes, NO_ACTION'),
             (N'integracion.VinculosParticipante', N'FK_VinculosParticipante_Usuarios_UsuarioId', N'FK -> seguridad.Usuarios, NO_ACTION')) v(Tabla, Objeto, Esperado)
LEFT JOIN sys.indexes i ON i.object_id = OBJECT_ID(v.Tabla) AND i.name = v.Objeto
LEFT JOIN sys.foreign_keys fk ON fk.parent_object_id = OBJECT_ID(v.Tabla) AND fk.name = v.Objeto
LEFT JOIN sys.check_constraints cc ON cc.parent_object_id = OBJECT_ID(v.Tabla) AND cc.name = v.Objeto;

-- Esperado tras la migración, mientras no se ingieran eventos nuevos: los 26 eventos demo con Resultado = 'Aceptado'
-- y Anomalia NULL (FueraDeDefault = 0) y 0 vínculos manuales.
IF COL_LENGTH(N'integracion.EventosParticipante', N'Resultado') IS NOT NULL
    EXEC (N'SELECT N''EventosParticipante'' AS Tabla, COUNT(*) AS Filas,
                 SUM(CASE WHEN Resultado = N''Aceptado'' THEN 1 ELSE 0 END) AS Aceptados,
                 SUM(CASE WHEN Anomalia IS NULL THEN 1 ELSE 0 END) AS SinAnomalia,
                 SUM(CASE WHEN Resultado <> N''Aceptado'' OR Anomalia IS NOT NULL THEN 1 ELSE 0 END) AS FueraDeDefault
          FROM integracion.EventosParticipante
          UNION ALL
          SELECT N''VinculosParticipante'', COUNT(*), NULL, NULL, NULL FROM integracion.VinculosParticipante;');
GO

-- Fase 8: CK_AuditoriaSesiones_Accion agrega AsistenciaProcesada y AsistenciaRecalculada (migración
-- Fase8AuditoriaAsistencia). Esperado: Existe = 1, NoConfiable = 0, EnumEstricto = 1, ValoresPresentes = 8.
PRINT N'== CHECK de AuditoriaSesiones.Accion (Fase 8) ==';
SELECT v.Objeto,
       CASE WHEN cc.name IS NOT NULL THEN 1 ELSE 0 END AS Existe,
       cc.is_not_trusted AS NoConfiable,
       CASE WHEN cc.definition LIKE N'%COLLATE Latin1_General_100_BIN2%' AND cc.definition LIKE N'%datalength%rtrim%' THEN 1 ELSE 0 END AS EnumEstricto,
       (SELECT COUNT(*) FROM (VALUES (N'Creada'), (N'Modificada'), (N'Iniciada'), (N'Finalizada'), (N'Cancelada'),
                                     (N'ParticipanteVinculado'), (N'AsistenciaProcesada'), (N'AsistenciaRecalculada')) a(Valor)
        WHERE cc.definition LIKE N'%N''' + a.Valor + N'''%') AS ValoresPresentes
FROM (VALUES (N'CK_AuditoriaSesiones_Accion')) v(Objeto)
LEFT JOIN sys.check_constraints cc ON cc.parent_object_id = OBJECT_ID(N'academico.AuditoriaSesiones') AND cc.name = v.Objeto;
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
    SELECT N'Usuarios demo (11 tras la Fase 3)' AS Dato, COUNT(*) AS Total FROM seguridad.Usuarios WHERE Email LIKE N'%@demo.aulacheck.test'
    UNION ALL SELECT N'Administrador demo (admin@demo.aulacheck.test)', COUNT(*) FROM seguridad.Usuarios
        WHERE Email = N'admin@demo.aulacheck.test' AND Rol = N'Administrador'
    UNION ALL SELECT N'Administrador demo con ficha de docente o estudiante (debe ser 0)', COUNT(*) FROM seguridad.Usuarios u
        WHERE u.Email = N'admin@demo.aulacheck.test'
          AND (EXISTS (SELECT 1 FROM academico.Docentes d WHERE d.UsuarioId = u.Id)
               OR EXISTS (SELECT 1 FROM academico.Estudiantes e WHERE e.UsuarioId = u.Id))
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
