-- =============================================================================
-- AulaCheck - Migración 0004_Fase6SesionesYAuditoria (script IDEMPOTENTE de REVISIÓN)
-- Generado con: dotnet ef migrations script Fase4SesionesYRevocacion Fase6SesionesYAuditoria --idempotent
-- (configuración Release). Requiere que 0003_Fase4SesionesYRevocacion ya esté aplicada.
-- (La Fase 5 no tuvo migración.)
-- Solo para revisión. La forma oficial de aplicar migraciones es scripts\db-update.ps1,
-- que verifica que el destino sea exactamente AulaCheckDB.
-- Contenido:
--   academico.Asignaturas: + ToleranciaMinutosPredeterminada int NOT NULL DEFAULT 10 (CHECK 0-60) y
--     + PorcentajeMinimoPredeterminado decimal(5,2) NOT NULL DEFAULT 75 (CHECK 0-100). Las filas existentes
--     reciben 10 y 75 por el DEFAULT.
--   academico.SesionesClase: CK_SesionesClase_Estado se elimina y se vuelve a crear agregando N'Cancelada'
--     (solo amplía el dominio; misma expresión estricta con intercalación binaria y DATALENGTH/RTRIM);
--     + ParametrosPersonalizados bit NOT NULL DEFAULT 0; + SerieId uniqueidentifier NULL con
--     IX_SesionesClase_SerieId; + índice único filtrado UX_SesionesClase_Asignatura_Inicio
--     (AsignaturaId, InicioProgramadoUtc) WHERE [Estado] <> N'Cancelada'.
--   + academico.AuditoriaSesiones (Id bigint IDENTITY, SesionClaseId FK -> SesionesClase NO ACTION,
--     Accion nvarchar(20) con CHECK estricto, UsuarioId FK -> seguridad.Usuarios NO ACTION, FechaUtc datetime2,
--     Detalle nvarchar(4000) NULL) con IX_AuditoriaSesiones_SesionClaseId_FechaUtc, IX_AuditoriaSesiones_FechaUtc
--     e IX_AuditoriaSesiones_UsuarioId_FechaUtc (este último sirve a la FK de UsuarioId y al filtro ?usuarioId=).
-- El único DROP es el del CHECK de Estado, que se recrea en la misma transacción. No contiene ALTER COLUMN,
-- UPDATE, DELETE ni TRUNCATE. No toca otras bases.
-- =============================================================================
USE AulaCheckDB;
GO

IF DB_NAME() <> N'AulaCheckDB'
BEGIN
    RAISERROR(N'ABORTADO: el contexto no es AulaCheckDB.', 16, 1);
    SET NOEXEC ON;
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    ALTER TABLE [academico].[SesionesClase] DROP CONSTRAINT [CK_SesionesClase_Estado];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    ALTER TABLE [academico].[SesionesClase] ADD [ParametrosPersonalizados] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    ALTER TABLE [academico].[SesionesClase] ADD [SerieId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    ALTER TABLE [academico].[Asignaturas] ADD [PorcentajeMinimoPredeterminado] decimal(5,2) NOT NULL DEFAULT 75.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    ALTER TABLE [academico].[Asignaturas] ADD [ToleranciaMinutosPredeterminada] int NOT NULL DEFAULT 10;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    CREATE TABLE [academico].[AuditoriaSesiones] (
        [Id] bigint NOT NULL IDENTITY,
        [SesionClaseId] int NOT NULL,
        [Accion] nvarchar(20) NOT NULL,
        [UsuarioId] int NOT NULL,
        [FechaUtc] datetime2 NOT NULL,
        [Detalle] nvarchar(4000) NULL,
        CONSTRAINT [PK_AuditoriaSesiones] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_AuditoriaSesiones_Accion] CHECK ([Accion] COLLATE Latin1_General_100_BIN2 IN (N'Creada', N'Modificada', N'Iniciada', N'Finalizada', N'Cancelada') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion]))),
        CONSTRAINT [FK_AuditoriaSesiones_SesionesClase_SesionClaseId] FOREIGN KEY ([SesionClaseId]) REFERENCES [academico].[SesionesClase] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_AuditoriaSesiones_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [seguridad].[Usuarios] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    CREATE INDEX [IX_SesionesClase_SerieId] ON [academico].[SesionesClase] ([SerieId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_SesionesClase_Asignatura_Inicio] ON [academico].[SesionesClase] ([AsignaturaId], [InicioProgramadoUtc]) WHERE [Estado] <> N''Cancelada''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[SesionesClase] ADD CONSTRAINT [CK_SesionesClase_Estado] CHECK ([Estado] COLLATE Latin1_General_100_BIN2 IN (N''Programada'', N''EnCurso'', N''Finalizada'', N''Procesada'', N''Cancelada'') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[Asignaturas] ADD CONSTRAINT [CK_Asignaturas_PorcentajeMinimoPredeterminado] CHECK ([PorcentajeMinimoPredeterminado] BETWEEN 0 AND 100)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[Asignaturas] ADD CONSTRAINT [CK_Asignaturas_ToleranciaMinutosPredeterminada] CHECK ([ToleranciaMinutosPredeterminada] BETWEEN 0 AND 60)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    CREATE INDEX [IX_AuditoriaSesiones_FechaUtc] ON [academico].[AuditoriaSesiones] ([FechaUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    CREATE INDEX [IX_AuditoriaSesiones_SesionClaseId_FechaUtc] ON [academico].[AuditoriaSesiones] ([SesionClaseId], [FechaUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    CREATE INDEX [IX_AuditoriaSesiones_UsuarioId_FechaUtc] ON [academico].[AuditoriaSesiones] ([UsuarioId], [FechaUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112132117_Fase6SesionesYAuditoria'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112132117_Fase6SesionesYAuditoria', N'10.0.15');
END;

COMMIT;
GO



SET NOEXEC OFF;
GO
