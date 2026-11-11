-- =============================================================================
-- AulaCheck - Migración 0001_InicialAulaCheck (script IDEMPOTENTE de REVISIÓN)
-- Generado con: dotnet ef migrations script --idempotent (configuración Release).
-- Solo para revisión. La forma oficial de aplicar migraciones es scripts\db-update.ps1,
-- que verifica que el destino sea exactamente AulaCheckDB.
-- Este script NO crea la base de datos: AulaCheckDB debe existir.
-- No contiene DROP, DELETE ni TRUNCATE. No toca otras bases.
-- =============================================================================
USE AulaCheckDB;
GO

IF DB_NAME() <> N'AulaCheckDB'
BEGIN
    RAISERROR(N'ABORTADO: el contexto no es AulaCheckDB.', 16, 1);
    SET NOEXEC ON;
END;
GO

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    IF SCHEMA_ID(N'academico') IS NULL EXEC(N'CREATE SCHEMA [academico];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    IF SCHEMA_ID(N'integracion') IS NULL EXEC(N'CREATE SCHEMA [integracion];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    IF SCHEMA_ID(N'seguridad') IS NULL EXEC(N'CREATE SCHEMA [seguridad];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [integracion].[Sincronizaciones] (
        [Id] int NOT NULL IDENTITY,
        [Proveedor] nvarchar(30) NOT NULL,
        [Tipo] nvarchar(30) NOT NULL,
        [InicioUtc] datetime2 NOT NULL,
        [FinUtc] datetime2 NULL,
        [Resultado] nvarchar(20) NOT NULL,
        [Detalle] nvarchar(max) NULL,
        CONSTRAINT [PK_Sincronizaciones] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Sincronizaciones_Resultado] CHECK ([Resultado] IN (N'EnCurso', N'Exitosa', N'Fallida'))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [seguridad].[Usuarios] (
        [Id] int NOT NULL IDENTITY,
        [Email] nvarchar(256) NOT NULL,
        [PasswordHash] nvarchar(512) NOT NULL,
        [NombreCompleto] nvarchar(150) NOT NULL,
        [Rol] nvarchar(20) NOT NULL,
        [Activo] bit NOT NULL DEFAULT CAST(1 AS bit),
        [CreadoEnUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UltimoAccesoUtc] datetime2 NULL,
        CONSTRAINT [PK_Usuarios] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Usuarios_Rol] CHECK ([Rol] IN (N'Docente', N'Estudiante'))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [integracion].[VinculosExternos] (
        [Id] int NOT NULL IDENTITY,
        [Proveedor] nvarchar(30) NOT NULL,
        [TipoEntidad] nvarchar(30) NOT NULL,
        [EntidadId] int NOT NULL,
        [IdExterno] nvarchar(100) NOT NULL,
        CONSTRAINT [PK_VinculosExternos] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_VinculosExternos_TipoEntidad] CHECK ([TipoEntidad] IN (N'Docente', N'Estudiante', N'Asignatura', N'Matricula', N'SesionClase'))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[Docentes] (
        [Id] int NOT NULL IDENTITY,
        [UsuarioId] int NOT NULL,
        [CodigoEmpleado] nvarchar(20) NOT NULL,
        [Departamento] nvarchar(100) NULL,
        CONSTRAINT [PK_Docentes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Docentes_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [seguridad].[Usuarios] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[Estudiantes] (
        [Id] int NOT NULL IDENTITY,
        [UsuarioId] int NULL,
        [NumeroCuenta] nvarchar(20) NOT NULL,
        [NombreCompleto] nvarchar(150) NOT NULL,
        [EmailInstitucional] nvarchar(256) NOT NULL,
        [Activo] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_Estudiantes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Estudiantes_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [seguridad].[Usuarios] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[Asignaturas] (
        [Id] int NOT NULL IDENTITY,
        [Codigo] nvarchar(20) NOT NULL,
        [Nombre] nvarchar(150) NOT NULL,
        [Seccion] nvarchar(10) NOT NULL,
        [Periodo] nvarchar(20) NOT NULL,
        [DocenteId] int NOT NULL,
        [Activa] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_Asignaturas] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Asignaturas_Docentes_DocenteId] FOREIGN KEY ([DocenteId]) REFERENCES [academico].[Docentes] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[Matriculas] (
        [Id] int NOT NULL IDENTITY,
        [AsignaturaId] int NOT NULL,
        [EstudianteId] int NOT NULL,
        [Estado] nvarchar(20) NOT NULL,
        [FechaMatriculaUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_Matriculas] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Matriculas_Estado] CHECK ([Estado] IN (N'Activa', N'Retirada')),
        CONSTRAINT [FK_Matriculas_Asignaturas_AsignaturaId] FOREIGN KEY ([AsignaturaId]) REFERENCES [academico].[Asignaturas] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Matriculas_Estudiantes_EstudianteId] FOREIGN KEY ([EstudianteId]) REFERENCES [academico].[Estudiantes] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[SesionesClase] (
        [Id] int NOT NULL IDENTITY,
        [AsignaturaId] int NOT NULL,
        [Titulo] nvarchar(150) NOT NULL,
        [InicioProgramadoUtc] datetime2 NOT NULL,
        [FinProgramadoUtc] datetime2 NOT NULL,
        [InicioRealUtc] datetime2 NULL,
        [FinRealUtc] datetime2 NULL,
        [Estado] nvarchar(20) NOT NULL,
        [ToleranciaMinutos] int NOT NULL DEFAULT 10,
        [PorcentajeMinimo] decimal(5,2) NOT NULL DEFAULT 75.0,
        CONSTRAINT [PK_SesionesClase] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_SesionesClase_Estado] CHECK ([Estado] IN (N'Programada', N'EnCurso', N'Finalizada', N'Procesada')),
        CONSTRAINT [CK_SesionesClase_FinProgramado] CHECK ([FinProgramadoUtc] > [InicioProgramadoUtc]),
        CONSTRAINT [CK_SesionesClase_FinReal] CHECK ([FinRealUtc] IS NULL OR [InicioRealUtc] IS NULL OR [FinRealUtc] >= [InicioRealUtc]),
        CONSTRAINT [CK_SesionesClase_PorcentajeMinimo] CHECK ([PorcentajeMinimo] BETWEEN 0 AND 100),
        CONSTRAINT [CK_SesionesClase_ToleranciaMinutos] CHECK ([ToleranciaMinutos] BETWEEN 0 AND 60),
        CONSTRAINT [FK_SesionesClase_Asignaturas_AsignaturaId] FOREIGN KEY ([AsignaturaId]) REFERENCES [academico].[Asignaturas] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[Asistencias] (
        [Id] int NOT NULL IDENTITY,
        [SesionClaseId] int NOT NULL,
        [EstudianteId] int NOT NULL,
        [Estado] nvarchar(20) NOT NULL,
        [PrimeraEntradaUtc] datetime2 NULL,
        [UltimaSalidaUtc] datetime2 NULL,
        [MinutosConectado] decimal(7,2) NOT NULL,
        [PorcentajeConexion] decimal(5,2) NOT NULL,
        [NumeroReconexiones] int NOT NULL,
        [EsAjusteManual] bit NOT NULL DEFAULT CAST(0 AS bit),
        [Observacion] nvarchar(500) NULL,
        [CalculadoEnUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_Asistencias] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Asistencias_Estado] CHECK ([Estado] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')),
        CONSTRAINT [CK_Asistencias_MinutosConectado] CHECK ([MinutosConectado] >= 0),
        CONSTRAINT [CK_Asistencias_NumeroReconexiones] CHECK ([NumeroReconexiones] >= 0),
        CONSTRAINT [CK_Asistencias_PorcentajeConexion] CHECK ([PorcentajeConexion] BETWEEN 0 AND 100),
        CONSTRAINT [FK_Asistencias_Estudiantes_EstudianteId] FOREIGN KEY ([EstudianteId]) REFERENCES [academico].[Estudiantes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Asistencias_SesionesClase_SesionClaseId] FOREIGN KEY ([SesionClaseId]) REFERENCES [academico].[SesionesClase] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[Participaciones] (
        [Id] bigint NOT NULL IDENTITY,
        [SesionClaseId] int NOT NULL,
        [EstudianteId] int NOT NULL,
        [EntradaUtc] datetime2 NOT NULL,
        [SalidaUtc] datetime2 NULL,
        CONSTRAINT [PK_Participaciones] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Participaciones_SalidaUtc] CHECK ([SalidaUtc] IS NULL OR [SalidaUtc] >= [EntradaUtc]),
        CONSTRAINT [FK_Participaciones_Estudiantes_EstudianteId] FOREIGN KEY ([EstudianteId]) REFERENCES [academico].[Estudiantes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Participaciones_SesionesClase_SesionClaseId] FOREIGN KEY ([SesionClaseId]) REFERENCES [academico].[SesionesClase] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [integracion].[ReunionesVirtuales] (
        [Id] int NOT NULL IDENTITY,
        [SesionClaseId] int NOT NULL,
        [Proveedor] nvarchar(30) NOT NULL,
        [IdReunionExterna] nvarchar(100) NOT NULL,
        [CreadaEnUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_ReunionesVirtuales] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReunionesVirtuales_SesionesClase_SesionClaseId] FOREIGN KEY ([SesionClaseId]) REFERENCES [academico].[SesionesClase] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [academico].[AjustesAsistencia] (
        [Id] int NOT NULL IDENTITY,
        [AsistenciaId] int NOT NULL,
        [EstadoAnterior] nvarchar(20) NOT NULL,
        [EstadoNuevo] nvarchar(20) NOT NULL,
        [Motivo] nvarchar(500) NOT NULL,
        [UsuarioId] int NOT NULL,
        [FechaUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_AjustesAsistencia] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_AjustesAsistencia_EstadoAnterior] CHECK ([EstadoAnterior] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')),
        CONSTRAINT [CK_AjustesAsistencia_EstadoNuevo] CHECK ([EstadoNuevo] IN (N'Presente', N'Tarde', N'Ausente', N'Justificado')),
        CONSTRAINT [FK_AjustesAsistencia_Asistencias_AsistenciaId] FOREIGN KEY ([AsistenciaId]) REFERENCES [academico].[Asistencias] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AjustesAsistencia_Usuarios_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [seguridad].[Usuarios] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE TABLE [integracion].[EventosParticipante] (
        [Id] bigint NOT NULL IDENTITY,
        [ReunionVirtualId] int NOT NULL,
        [IdParticipanteExterno] nvarchar(100) NOT NULL,
        [NombreMostrado] nvarchar(150) NOT NULL,
        [Email] nvarchar(256) NULL,
        [TipoEvento] nvarchar(20) NOT NULL,
        [OcurridoEnUtc] datetime2 NOT NULL,
        [RecibidoEnUtc] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [ClaveIdempotencia] nvarchar(200) NOT NULL,
        [EstudianteId] int NULL,
        [ProcesadoEnUtc] datetime2 NULL,
        CONSTRAINT [PK_EventosParticipante] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_EventosParticipante_TipoEvento] CHECK ([TipoEvento] IN (N'Ingreso', N'Salida')),
        CONSTRAINT [FK_EventosParticipante_Estudiantes_EstudianteId] FOREIGN KEY ([EstudianteId]) REFERENCES [academico].[Estudiantes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_EventosParticipante_ReunionesVirtuales_ReunionVirtualId] FOREIGN KEY ([ReunionVirtualId]) REFERENCES [integracion].[ReunionesVirtuales] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_AjustesAsistencia_AsistenciaId] ON [academico].[AjustesAsistencia] ([AsistenciaId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_AjustesAsistencia_UsuarioId] ON [academico].[AjustesAsistencia] ([UsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_Asignaturas_DocenteId] ON [academico].[Asignaturas] ([DocenteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Asignaturas_Codigo_Seccion_Periodo] ON [academico].[Asignaturas] ([Codigo], [Seccion], [Periodo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_Asistencias_EstudianteId] ON [academico].[Asistencias] ([EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Asistencias_SesionClaseId_EstudianteId] ON [academico].[Asistencias] ([SesionClaseId], [EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Docentes_CodigoEmpleado] ON [academico].[Docentes] ([CodigoEmpleado]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Docentes_UsuarioId] ON [academico].[Docentes] ([UsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Estudiantes_EmailInstitucional] ON [academico].[Estudiantes] ([EmailInstitucional]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Estudiantes_NumeroCuenta] ON [academico].[Estudiantes] ([NumeroCuenta]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Estudiantes_UsuarioId] ON [academico].[Estudiantes] ([UsuarioId]) WHERE [UsuarioId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_EventosParticipante_EstudianteId] ON [integracion].[EventosParticipante] ([EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_EventosParticipante_ReunionVirtualId_OcurridoEnUtc] ON [integracion].[EventosParticipante] ([ReunionVirtualId], [OcurridoEnUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_EventosParticipante_ClaveIdempotencia] ON [integracion].[EventosParticipante] ([ClaveIdempotencia]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_Matriculas_EstudianteId] ON [academico].[Matriculas] ([EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Matriculas_AsignaturaId_EstudianteId] ON [academico].[Matriculas] ([AsignaturaId], [EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_Participaciones_EstudianteId] ON [academico].[Participaciones] ([EstudianteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Participaciones_SesionClaseId_EstudianteId_EntradaUtc] ON [academico].[Participaciones] ([SesionClaseId], [EstudianteId], [EntradaUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_ReunionesVirtuales_Proveedor_IdReunionExterna] ON [integracion].[ReunionesVirtuales] ([Proveedor], [IdReunionExterna]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_ReunionesVirtuales_SesionClaseId] ON [integracion].[ReunionesVirtuales] ([SesionClaseId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE INDEX [IX_SesionesClase_AsignaturaId_InicioProgramadoUtc] ON [academico].[SesionesClase] ([AsignaturaId], [InicioProgramadoUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Usuarios_Email] ON [seguridad].[Usuarios] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_VinculosExternos_Proveedor_TipoEntidad_EntidadId] ON [integracion].[VinculosExternos] ([Proveedor], [TipoEntidad], [EntidadId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    CREATE UNIQUE INDEX [UX_VinculosExternos_Proveedor_TipoEntidad_IdExterno] ON [integracion].[VinculosExternos] ([Proveedor], [TipoEntidad], [IdExterno]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111061910_InicialAulaCheck'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111061910_InicialAulaCheck', N'10.0.15');
END;

COMMIT;
GO


SET NOEXEC OFF;
GO
