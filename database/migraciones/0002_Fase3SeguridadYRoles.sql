-- =============================================================================
-- AulaCheck - Migración 0002_Fase3SeguridadYRoles (script IDEMPOTENTE de REVISIÓN)
-- Generado con: dotnet ef migrations script InicialAulaCheck Fase3SeguridadYRoles --idempotent
-- (configuración Release). Requiere que 0001_InicialAulaCheck ya esté aplicada.
-- Solo para revisión. La forma oficial de aplicar migraciones es scripts\db-update.ps1,
-- que verifica que el destino sea exactamente AulaCheckDB.
-- Contenido: columnas Usuarios.IntentosFallidosConsecutivos (int NOT NULL DEFAULT 0) y
-- Usuarios.BloqueadoHastaUtc (datetime2 NULL); CHECK CK_Usuarios_IntentosFallidosConsecutivos;
-- recreación de los 9 CHECK de enums (rol 'Administrador'; sensibles a mayúsculas y sin
-- espacios al inicio ni al final, D-02). Los CHECK se crean WITH CHECK: si alguna fila no
-- cumpliera, la transacción falla sin modificar nada.
-- Solo elimina y vuelve a crear restricciones CHECK. No contiene DROP TABLE, DROP COLUMN,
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
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [integracion].[VinculosExternos] DROP CONSTRAINT [CK_VinculosExternos_TipoEntidad];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [seguridad].[Usuarios] DROP CONSTRAINT [CK_Usuarios_Rol];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [integracion].[Sincronizaciones] DROP CONSTRAINT [CK_Sincronizaciones_Resultado];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [academico].[SesionesClase] DROP CONSTRAINT [CK_SesionesClase_Estado];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [academico].[Matriculas] DROP CONSTRAINT [CK_Matriculas_Estado];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [integracion].[EventosParticipante] DROP CONSTRAINT [CK_EventosParticipante_TipoEvento];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [academico].[Asistencias] DROP CONSTRAINT [CK_Asistencias_Estado];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [academico].[AjustesAsistencia] DROP CONSTRAINT [CK_AjustesAsistencia_EstadoAnterior];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [academico].[AjustesAsistencia] DROP CONSTRAINT [CK_AjustesAsistencia_EstadoNuevo];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [seguridad].[Usuarios] ADD [BloqueadoHastaUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    ALTER TABLE [seguridad].[Usuarios] ADD [IntentosFallidosConsecutivos] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [integracion].[VinculosExternos] ADD CONSTRAINT [CK_VinculosExternos_TipoEntidad] CHECK ([TipoEntidad] COLLATE Latin1_General_100_BIN2 IN (N''Docente'', N''Estudiante'', N''Asignatura'', N''Matricula'', N''SesionClase'') AND DATALENGTH([TipoEntidad]) = DATALENGTH(RTRIM([TipoEntidad])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [seguridad].[Usuarios] ADD CONSTRAINT [CK_Usuarios_IntentosFallidosConsecutivos] CHECK ([IntentosFallidosConsecutivos] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [seguridad].[Usuarios] ADD CONSTRAINT [CK_Usuarios_Rol] CHECK ([Rol] COLLATE Latin1_General_100_BIN2 IN (N''Docente'', N''Estudiante'', N''Administrador'') AND DATALENGTH([Rol]) = DATALENGTH(RTRIM([Rol])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [integracion].[Sincronizaciones] ADD CONSTRAINT [CK_Sincronizaciones_Resultado] CHECK ([Resultado] COLLATE Latin1_General_100_BIN2 IN (N''EnCurso'', N''Exitosa'', N''Fallida'') AND DATALENGTH([Resultado]) = DATALENGTH(RTRIM([Resultado])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[SesionesClase] ADD CONSTRAINT [CK_SesionesClase_Estado] CHECK ([Estado] COLLATE Latin1_General_100_BIN2 IN (N''Programada'', N''EnCurso'', N''Finalizada'', N''Procesada'') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[Matriculas] ADD CONSTRAINT [CK_Matriculas_Estado] CHECK ([Estado] COLLATE Latin1_General_100_BIN2 IN (N''Activa'', N''Retirada'') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [integracion].[EventosParticipante] ADD CONSTRAINT [CK_EventosParticipante_TipoEvento] CHECK ([TipoEvento] COLLATE Latin1_General_100_BIN2 IN (N''Ingreso'', N''Salida'') AND DATALENGTH([TipoEvento]) = DATALENGTH(RTRIM([TipoEvento])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[Asistencias] ADD CONSTRAINT [CK_Asistencias_Estado] CHECK ([Estado] COLLATE Latin1_General_100_BIN2 IN (N''Presente'', N''Tarde'', N''Ausente'', N''Justificado'') AND DATALENGTH([Estado]) = DATALENGTH(RTRIM([Estado])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[AjustesAsistencia] ADD CONSTRAINT [CK_AjustesAsistencia_EstadoAnterior] CHECK ([EstadoAnterior] COLLATE Latin1_General_100_BIN2 IN (N''Presente'', N''Tarde'', N''Ausente'', N''Justificado'') AND DATALENGTH([EstadoAnterior]) = DATALENGTH(RTRIM([EstadoAnterior])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    EXEC(N'ALTER TABLE [academico].[AjustesAsistencia] ADD CONSTRAINT [CK_AjustesAsistencia_EstadoNuevo] CHECK ([EstadoNuevo] COLLATE Latin1_General_100_BIN2 IN (N''Presente'', N''Tarde'', N''Ausente'', N''Justificado'') AND DATALENGTH([EstadoNuevo]) = DATALENGTH(RTRIM([EstadoNuevo])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070942_Fase3SeguridadYRoles'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111070942_Fase3SeguridadYRoles', N'10.0.15');
END;

COMMIT;
GO


SET NOEXEC OFF;
GO
