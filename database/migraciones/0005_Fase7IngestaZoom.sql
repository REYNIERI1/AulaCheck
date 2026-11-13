-- =============================================================================
-- AulaCheck - Migración 0005_Fase7IngestaZoom (script IDEMPOTENTE de REVISIÓN)
-- Generado con: dotnet ef migrations script Fase6SesionesYAuditoria Fase7IngestaZoom --idempotent
-- (configuración Release). Requiere que 0004_Fase6SesionesYAuditoria ya esté aplicada.
-- Solo para revisión. La forma oficial de aplicar migraciones es scripts\db-update.ps1,
-- que verifica que el destino sea exactamente AulaCheckDB.
-- Contenido (Zoom es SIMULADO: ZoomSimulator; no hay integración real):
--   integracion.EventosParticipante:
--     + Resultado nvarchar(20) NOT NULL DEFAULT N'Aceptado' con CK_EventosParticipante_Resultado
--       (enum estricto D-02: Aceptado, Rechazado). Las filas existentes reciben 'Aceptado' por el DEFAULT.
--     + Anomalia nvarchar(40) NULL con CK_EventosParticipante_Anomalia (códigos estrictos: INGRESO_REPETIDO,
--       SALIDA_SIN_ENTRADA, AJUSTADO_AL_INICIO, AJUSTADO_AL_FIN, EVENTO_TARDIO, EVENTO_FUTURO, FUERA_DE_HORARIO,
--       ASISTENCIA_PROCESADA; NULL válido). Las filas existentes quedan en NULL.
--     + IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno.
--   + integracion.VinculosParticipante (Id int IDENTITY, ReunionVirtualId FK -> ReunionesVirtuales NO ACTION,
--     IdParticipanteExterno nvarchar(100), EstudianteId FK -> academico.Estudiantes NO ACTION,
--     UsuarioId FK -> seguridad.Usuarios NO ACTION, FechaUtc datetime2) con
--     UX_VinculosParticipante_Reunion_Participante (ReunionVirtualId, IdParticipanteExterno),
--     IX_VinculosParticipante_EstudianteId e IX_VinculosParticipante_UsuarioId.
--   academico.AuditoriaSesiones.Accion: ALTER COLUMN que AMPLÍA nvarchar(20) -> nvarchar(30)
--     (ParticipanteVinculado tiene 21 caracteres). CK_AuditoriaSesiones_Accion se elimina y se vuelve a crear
--     agregando N'ParticipanteVinculado' (solo amplía el dominio; misma expresión estricta).
--     El bloque que busca un DEFAULT de Accion no hace nada: la columna no tiene DEFAULT.
-- El único DROP es el del CHECK de Accion, que se recrea en la misma transacción. El único ALTER COLUMN amplía.
-- No contiene UPDATE, DELETE ni TRUNCATE. No toca otras bases.
-- La reversión (Down) aborta con THROW 50007 si ya existen datos propios de la Fase 7.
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
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    ALTER TABLE [academico].[AuditoriaSesiones] DROP CONSTRAINT [CK_AuditoriaSesiones_Accion];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    ALTER TABLE [integracion].[EventosParticipante] ADD [Anomalia] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    ALTER TABLE [integracion].[EventosParticipante] ADD [Resultado] nvarchar(20) NOT NULL DEFAULT N'Aceptado';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[academico].[AuditoriaSesiones]') AND [c].[name] = N'Accion');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [academico].[AuditoriaSesiones] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [academico].[AuditoriaSesiones] ALTER COLUMN [Accion] nvarchar(30) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    CREATE TABLE [integracion].[VinculosParticipante] (
        [Id] int NOT NULL IDENTITY,
        [ReunionVirtualId] int NOT NULL,
        [IdParticipanteExterno] nvarchar(100) NOT NULL,
        [EstudianteId] int NOT NULL,
        [UsuarioId] int NOT NULL,
        [FechaUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_VinculosParticipante] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_VinculosParticipante_Estudiantes_EstudianteId] FOREIGN KEY ([EstudianteId]) REFERENCES [academico].[Estudiantes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_VinculosParticipante_ReunionesVirtuales_ReunionVirtualId] FOREIGN KEY ([ReunionVirtualId]) REFERENCES [integracion].[ReunionesVirtuales] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_VinculosParticipante_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [seguridad].[Usuarios] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    CREATE INDEX [IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno] ON [integracion].[EventosParticipante] ([ReunionVirtualId], [IdParticipanteExterno]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    EXEC(N'ALTER TABLE [integracion].[EventosParticipante] ADD CONSTRAINT [CK_EventosParticipante_Anomalia] CHECK ([Anomalia] COLLATE Latin1_General_100_BIN2 IN (N''INGRESO_REPETIDO'', N''SALIDA_SIN_ENTRADA'', N''AJUSTADO_AL_INICIO'', N''AJUSTADO_AL_FIN'', N''EVENTO_TARDIO'', N''EVENTO_FUTURO'', N''FUERA_DE_HORARIO'', N''ASISTENCIA_PROCESADA'') AND DATALENGTH([Anomalia]) = DATALENGTH(RTRIM([Anomalia])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    EXEC(N'ALTER TABLE [integracion].[EventosParticipante] ADD CONSTRAINT [CK_EventosParticipante_Resultado] CHECK ([Resultado] COLLATE Latin1_General_100_BIN2 IN (N''Aceptado'', N''Rechazado'') AND DATALENGTH([Resultado]) = DATALENGTH(RTRIM([Resultado])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[AuditoriaSesiones] ADD CONSTRAINT [CK_AuditoriaSesiones_Accion] CHECK ([Accion] COLLATE Latin1_General_100_BIN2 IN (N''Creada'', N''Modificada'', N''Iniciada'', N''Finalizada'', N''Cancelada'', N''ParticipanteVinculado'') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    CREATE INDEX [IX_VinculosParticipante_EstudianteId] ON [integracion].[VinculosParticipante] ([EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    CREATE INDEX [IX_VinculosParticipante_UsuarioId] ON [integracion].[VinculosParticipante] ([UsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    CREATE UNIQUE INDEX [UX_VinculosParticipante_Reunion_Participante] ON [integracion].[VinculosParticipante] ([ReunionVirtualId], [IdParticipanteExterno]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113004512_Fase7IngestaZoom'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261113004512_Fase7IngestaZoom', N'10.0.15');
END;

COMMIT;
GO


SET NOEXEC OFF;
GO
