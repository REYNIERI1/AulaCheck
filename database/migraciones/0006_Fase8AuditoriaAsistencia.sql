-- =============================================================================
-- AulaCheck - Migración 0006_Fase8AuditoriaAsistencia (script IDEMPOTENTE de REVISIÓN)
-- Generado con: dotnet ef migrations script Fase7IngestaZoom Fase8AuditoriaAsistencia --idempotent
-- (configuración Release). Requiere que 0005_Fase7IngestaZoom ya esté aplicada.
-- Solo para revisión. La forma oficial de aplicar migraciones es scripts\db-update.ps1,
-- que verifica que el destino sea exactamente AulaCheckDB.
-- Contenido:
--   academico.AuditoriaSesiones: CK_AuditoriaSesiones_Accion se elimina y se vuelve a crear agregando
--     N'AsistenciaProcesada' y N'AsistenciaRecalculada' (solo amplía el dominio; misma expresión estricta con
--     intercalación binaria y DATALENGTH/RTRIM). La columna ya es nvarchar(30) desde la Fase 7.
-- El único DROP es el del CHECK, que se recrea en la misma transacción. No contiene ALTER COLUMN,
-- UPDATE, DELETE ni TRUNCATE. No toca otras bases.
-- La reversión (Down) aborta con THROW 50008 si ya hay auditoría con las acciones de la Fase 8.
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
    WHERE [MigrationId] = N'20261113062023_Fase8AuditoriaAsistencia'
)
BEGIN
    ALTER TABLE [academico].[AuditoriaSesiones] DROP CONSTRAINT [CK_AuditoriaSesiones_Accion];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113062023_Fase8AuditoriaAsistencia'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[AuditoriaSesiones] ADD CONSTRAINT [CK_AuditoriaSesiones_Accion] CHECK ([Accion] COLLATE Latin1_General_100_BIN2 IN (N''Creada'', N''Modificada'', N''Iniciada'', N''Finalizada'', N''Cancelada'', N''ParticipanteVinculado'', N''AsistenciaProcesada'', N''AsistenciaRecalculada'') AND DATALENGTH([Accion]) = DATALENGTH(RTRIM([Accion])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113062023_Fase8AuditoriaAsistencia'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261113062023_Fase8AuditoriaAsistencia', N'10.0.15');
END;

COMMIT;
GO


SET NOEXEC OFF;
GO
