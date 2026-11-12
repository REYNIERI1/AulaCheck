-- =============================================================================
-- AulaCheck - Migración 0003_Fase4SesionesYRevocacion (script IDEMPOTENTE de REVISIÓN)
-- Generado con: dotnet ef migrations script Fase3SeguridadYRoles Fase4SesionesYRevocacion --idempotent
-- (configuración Release). Requiere que 0002_Fase3SeguridadYRoles ya esté aplicada.
-- Solo para revisión. La forma oficial de aplicar migraciones es scripts\db-update.ps1,
-- que verifica que el destino sea exactamente AulaCheckDB.
-- Contenido: columna Usuarios.SelloSeguridad (uniqueidentifier NOT NULL DEFAULT NEWID(); cada
-- fila existente recibe un GUID distinto); tabla seguridad.TokensRevocados (Id bigint IDENTITY,
-- Jti nvarchar(64), UsuarioId FK -> Usuarios ON DELETE NO ACTION, ExpiraEnUtc, RevocadoEnUtc
-- DEFAULT SYSUTCDATETIME()) con los índices UX_TokensRevocados_Jti (único),
-- IX_TokensRevocados_UsuarioId_ExpiraEnUtc e IX_TokensRevocados_ExpiraEnUtc.
-- Solo agrega objetos. No contiene DROP, ALTER COLUMN, UPDATE, DELETE ni TRUNCATE. No toca otras bases.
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
    WHERE [MigrationId] = N'20261112001450_Fase4SesionesYRevocacion'
)
BEGIN
    ALTER TABLE [seguridad].[Usuarios] ADD [SelloSeguridad] uniqueidentifier NOT NULL DEFAULT (NEWID());
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001450_Fase4SesionesYRevocacion'
)
BEGIN
    CREATE TABLE [seguridad].[TokensRevocados] (
        [Id] bigint NOT NULL IDENTITY,
        [Jti] nvarchar(64) NOT NULL,
        [UsuarioId] int NOT NULL,
        [ExpiraEnUtc] datetime2 NOT NULL,
        [RevocadoEnUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_TokensRevocados] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TokensRevocados_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [seguridad].[Usuarios] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001450_Fase4SesionesYRevocacion'
)
BEGIN
    CREATE INDEX [IX_TokensRevocados_ExpiraEnUtc] ON [seguridad].[TokensRevocados] ([ExpiraEnUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001450_Fase4SesionesYRevocacion'
)
BEGIN
    CREATE INDEX [IX_TokensRevocados_UsuarioId_ExpiraEnUtc] ON [seguridad].[TokensRevocados] ([UsuarioId], [ExpiraEnUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001450_Fase4SesionesYRevocacion'
)
BEGIN
    CREATE UNIQUE INDEX [UX_TokensRevocados_Jti] ON [seguridad].[TokensRevocados] ([Jti]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001450_Fase4SesionesYRevocacion'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112001450_Fase4SesionesYRevocacion', N'10.0.15');
END;

COMMIT;
GO



SET NOEXEC OFF;
GO
