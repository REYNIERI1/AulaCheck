# Modelo de datos – AulaCheckDB

Propiedad del arquitecto. Lo implementan backend-dev (entidades de dominio) y sql-specialist (EF Core: configuración, migraciones y datos demo).

- **Motor:** SQL Server 2025, instancia local `.` (`MSSQLSERVER`), autenticación de Windows.
- **Base de datos:** `AulaCheckDB` (única permitida).
- **ORM:** EF Core 10, Code-First, con migraciones controladas (`scripts/db-update.ps1`).

## Principios
1. **Separación académico / integración.**
   - El esquema `academico` no conoce Canvas ni Zoom.
   - Todo lo externo (identificadores, reuniones y eventos crudos de los simuladores) vive en el esquema `integracion`.
   - Sustituir un simulador por una integración real solo agrega filas o proveedores en `integracion`, sin cambiar `academico`.
2. **Seguridad.**
   - Las contraseñas se guardan solo como hash (PBKDF2, mediante `PasswordHasher` de ASP.NET Core Identity).
   - No se almacenan credenciales ni tokens de Canvas o Zoom.
3. **Reingresos.** Un estudiante puede entrar y salir varias veces de una misma sesión:
   - Cada intervalo de conexión es una fila en `academico.Participaciones`.
   - Cada evento crudo es una fila en `integracion.EventosParticipante`.
   - La asistencia consolidada es **una** fila por (sesión, estudiante) en `academico.Asistencias`.
4. **Integridad.**
   - Restricciones `UNIQUE` contra duplicados y `CHECK` para enums y rangos.
   - FK con `NO ACTION` (Restrict) por defecto, para no borrar historial académico en cascada. Solo hay cascada en hijos puramente dependientes (indicados abajo).
5. **Fechas** en UTC (`datetime2`), con sufijo `Utc` en el nombre de la columna.
6. **Enums** guardados como texto (`nvarchar(20)`) con `CHECK`, para que sean legibles en SSMS. Desde la Fase 3 (D-02), los CHECK son **estrictos**: distinguen mayúsculas y rechazan espacios. Expresión: `[Col] COLLATE Latin1_General_100_BIN2 IN (...) AND DATALENGTH([Col]) = DATALENGTH(RTRIM([Col]))`.
7. **Usuario a Docente/Estudiante** (D-01, Fase 3): EF lo configura como N:1, sin navegación inversa, y la unicidad la garantiza el índice único. Así EF ya no desvincula en silencio: la base rechaza un segundo vínculo con el error 2601.

## Diagrama

```mermaid
erDiagram
    USUARIOS ||--o| DOCENTES : "es"
    USUARIOS ||--o| ESTUDIANTES : "es (opcional)"
    DOCENTES ||--o{ ASIGNATURAS : imparte
    ASIGNATURAS ||--o{ MATRICULAS : tiene
    ESTUDIANTES ||--o{ MATRICULAS : "se matricula"
    ASIGNATURAS ||--o{ SESIONES_CLASE : programa
    SESIONES_CLASE ||--o{ PARTICIPACIONES : registra
    ESTUDIANTES ||--o{ PARTICIPACIONES : "se conecta (n veces)"
    SESIONES_CLASE ||--o{ ASISTENCIAS : consolida
    ESTUDIANTES ||--o{ ASISTENCIAS : obtiene
    ASISTENCIAS ||--o{ AJUSTES_ASISTENCIA : audita
    USUARIOS ||--o{ AJUSTES_ASISTENCIA : realiza
    SESIONES_CLASE ||--o| REUNIONES_VIRTUALES : "se imparte en"
    REUNIONES_VIRTUALES ||--o{ EVENTOS_PARTICIPANTE : recibe
    ESTUDIANTES |o--o{ EVENTOS_PARTICIPANTE : "identificado como"
```

`integracion.VinculosExternos` relaciona de forma genérica (`TipoEntidad`, `EntidadId`) cualquier entidad académica con su identificador en un proveedor externo. No lleva FK física porque es polimórfica.

## Tablas

### Esquema `seguridad`
**Usuarios**
- `Id` int IDENTITY PK
- `Email` nvarchar(256) **UNIQUE**
- `PasswordHash` nvarchar(512) NOT NULL
- `NombreCompleto` nvarchar(150)
- `Rol` nvarchar(20), CHECK (`Docente`, `Estudiante`, `Administrador`). Desde la Fase 3.
- `Activo` bit, default 1
- `CreadoEnUtc` datetime2, default `SYSUTCDATETIME()`
- `UltimoAccesoUtc` datetime2 NULL
- `IntentosFallidosConsecutivos` int, default 0, CHECK >= 0 (Fase 3, bloqueo de cuenta)
- `BloqueadoHastaUtc` datetime2 NULL (Fase 3)
- `SelloSeguridad` uniqueidentifier, default NEWID() (Fase 4; viaja en el token como `sst`; se rota con logout-all)

**TokensRevocados** (Fase 4, revocación de tokens por `jti`)
- `Id` bigint PK
- `Jti` nvarchar(64) **UNIQUE**
- `UsuarioId` FK→Usuarios (NO ACTION); índice (`UsuarioId`, `ExpiraEnUtc`)
- `ExpiraEnUtc` datetime2, con índice
- `RevocadoEnUtc` datetime2, default `SYSUTCDATETIME()`

### Esquema `academico`
**Docentes**
- `Id` PK
- `UsuarioId` FK→Usuarios **UNIQUE** NOT NULL
- `CodigoEmpleado` nvarchar(20) **UNIQUE**
- `Departamento` nvarchar(100) NULL

**Estudiantes**
- `Id` PK
- `UsuarioId` FK→Usuarios NULL, **UNIQUE filtrado** (`WHERE UsuarioId IS NOT NULL`)
- `NumeroCuenta` nvarchar(20) **UNIQUE**
- `NombreCompleto` nvarchar(150)
- `EmailInstitucional` nvarchar(256) **UNIQUE**
- `Activo` bit, default 1

**Asignaturas**
- `Id` PK
- `Codigo` nvarchar(20)
- `Nombre` nvarchar(150)
- `Seccion` nvarchar(10)
- `Periodo` nvarchar(20)
- `DocenteId` FK→Docentes, con índice
- `Activa` bit, default 1
- `ToleranciaMinutosPredeterminada` int, default 10, CHECK 0–60 (Fase 6)
- `PorcentajeMinimoPredeterminado` decimal(5,2), default 75, CHECK 0–100 (Fase 6)
- **UNIQUE** (`Codigo`, `Seccion`, `Periodo`)

**Matriculas**
- `Id` PK
- `AsignaturaId` FK
- `EstudianteId` FK, con índice
- `Estado` nvarchar(20), CHECK (`Activa`, `Retirada`)
- `FechaMatriculaUtc` datetime2
- **UNIQUE** (`AsignaturaId`, `EstudianteId`)

**SesionesClase**
- `Id` PK
- `AsignaturaId` FK
- `Titulo` nvarchar(150)
- `InicioProgramadoUtc`, `FinProgramadoUtc` datetime2
- `InicioRealUtc`, `FinRealUtc` datetime2 NULL
- `Estado` nvarchar(20), CHECK (`Programada`, `EnCurso`, `Finalizada`, `Procesada`, `Cancelada`). `Cancelada` se agregó en la Fase 6.
- `ToleranciaMinutos` int, default 10, CHECK 0–60 (copia del valor predeterminado de la asignatura o un valor propio)
- `PorcentajeMinimo` decimal(5,2), default 75, CHECK 0–100
- `ParametrosPersonalizados` bit, default 0 (Fase 6)
- `SerieId` uniqueidentifier NULL, con índice (Fase 6; agrupa las sesiones de una recurrencia)
- CHECK `FinProgramadoUtc > InicioProgramadoUtc`
- CHECK `FinRealUtc IS NULL OR InicioRealUtc IS NULL OR FinRealUtc >= InicioRealUtc`
- Índice (`AsignaturaId`, `InicioProgramadoUtc`)
- **UNIQUE filtrado** (`AsignaturaId`, `InicioProgramadoUtc`) `WHERE Estado <> 'Cancelada'` (Fase 6)

**AuditoriaSesiones** (Fase 6)
- `Id` bigint PK
- `SesionClaseId` FK (NO ACTION)
- `Accion` nvarchar(30), CHECK (`Creada`, `Modificada`, `Iniciada`, `Finalizada`, `Cancelada`, `ParticipanteVinculado`). `ParticipanteVinculado` se agregó en la Fase 7.
- `UsuarioId` FK→Usuarios (NO ACTION)
- `FechaUtc` datetime2
- `Detalle` nvarchar(4000) NULL (JSON sin datos personales; el dominio rechaza valores más largos)
- Índices (`SesionClaseId`, `FechaUtc`), (`UsuarioId`, `FechaUtc`) y (`FechaUtc`)

**Participaciones** (un intervalo de conexión; puede haber varios por estudiante y sesión)
- `Id` bigint PK
- `SesionClaseId` FK, con **cascada** (depende totalmente de la sesión)
- `EstudianteId` FK
- `EntradaUtc` datetime2
- `SalidaUtc` datetime2 NULL (sigue conectado)
- CHECK `SalidaUtc IS NULL OR SalidaUtc >= EntradaUtc`
- **UNIQUE** (`SesionClaseId`, `EstudianteId`, `EntradaUtc`), para evitar intervalos duplicados
- Índice (`EstudianteId`)

**Asistencias** (una por sesión y estudiante)
- `Id` PK
- `SesionClaseId` FK
- `EstudianteId` FK
- `Estado` nvarchar(20), CHECK (`Presente`, `Tarde`, `Ausente`, `Justificado`)
- `PrimeraEntradaUtc`, `UltimaSalidaUtc` datetime2 NULL
- `MinutosConectado` decimal(7,2), CHECK ≥ 0
- `PorcentajeConexion` decimal(5,2), CHECK 0–100
- `NumeroReconexiones` int, CHECK ≥ 0
- `EsAjusteManual` bit, default 0
- `Observacion` nvarchar(500) NULL
- `CalculadoEnUtc` datetime2
- **UNIQUE** (`SesionClaseId`, `EstudianteId`)
- Índice (`EstudianteId`)

**AjustesAsistencia** (auditoría de los cambios manuales)
- `Id` PK
- `AsistenciaId` FK, con **cascada**
- `EstadoAnterior`, `EstadoNuevo` nvarchar(20), con CHECK
- `Motivo` nvarchar(500) NOT NULL
- `UsuarioId` FK→Usuarios
- `FechaUtc` datetime2

### Esquema `integracion`
**VinculosExternos**
- `Id` PK
- `Proveedor` nvarchar(30) (p. ej. `CanvasSimulator`)
- `TipoEntidad` nvarchar(30), CHECK (`Docente`, `Estudiante`, `Asignatura`, `Matricula`, `SesionClase`)
- `EntidadId` int
- `IdExterno` nvarchar(100)
- **UNIQUE** (`Proveedor`, `TipoEntidad`, `IdExterno`)
- **UNIQUE** (`Proveedor`, `TipoEntidad`, `EntidadId`)

**ReunionesVirtuales**
- `Id` PK
- `SesionClaseId` FK, **UNIQUE**
- `Proveedor` nvarchar(30) (p. ej. `ZoomSimulator`)
- `IdReunionExterna` nvarchar(100)
- `CreadaEnUtc` datetime2
- **UNIQUE** (`Proveedor`, `IdReunionExterna`)

**EventosParticipante** (eventos crudos recibidos del proveedor)
- `Id` bigint PK
- `ReunionVirtualId` FK, con **cascada**
- `IdParticipanteExterno` nvarchar(100)
- `NombreMostrado` nvarchar(150)
- `Email` nvarchar(256) NULL
- `TipoEvento` nvarchar(20), CHECK (`Ingreso`, `Salida`)
- `OcurridoEnUtc` datetime2
- `RecibidoEnUtc` datetime2, default `SYSUTCDATETIME()`
- `ClaveIdempotencia` nvarchar(200) **UNIQUE**
- `EstudianteId` FK NULL (se llena si el participante se identifica)
- `ProcesadoEnUtc` datetime2 NULL
- `Resultado` nvarchar(20), default `Aceptado`, CHECK (`Aceptado`, `Rechazado`) (Fase 7)
- `Anomalia` nvarchar(40) NULL, CHECK de códigos (Fase 7; ver el contrato)
- Índices (`ReunionVirtualId`, `OcurridoEnUtc`) y (`ReunionVirtualId`, `IdParticipanteExterno`) (Fase 7)

**VinculosParticipante** (Fase 7, vinculación manual de participantes no identificados)
- `Id` PK
- `ReunionVirtualId` FK (NO ACTION)
- `IdParticipanteExterno` nvarchar(100)
- `EstudianteId` FK (NO ACTION), con índice
- `UsuarioId` FK→Usuarios (NO ACTION)
- `FechaUtc` datetime2
- **UNIQUE** (`ReunionVirtualId`, `IdParticipanteExterno`)

**Sincronizaciones** (bitácora)
- `Id` PK
- `Proveedor` nvarchar(30)
- `Tipo` nvarchar(30)
- `InicioUtc` datetime2
- `FinUtc` datetime2 NULL
- `Resultado` nvarchar(20), CHECK (`EnCurso`, `Exitosa`, `Fallida`)
- `Detalle` nvarchar(max) NULL

## Datos de demostración (ficticios)
- Todos los nombres empiezan con `[DEMO]`, y los correos usan el dominio reservado `@demo.aulacheck.test`.
- Los números de cuenta son `DEMO-0001…` y los códigos de empleado `DEMO-D01…`.
- Contenido: 2 docentes, 10 estudiantes (8 con usuario), 3 asignaturas (sección `DEMO`, periodo `2026-III`) y matrículas.
- Sesiones:
  - 1 sesión **Finalizada**, con participaciones que incluyen **reingresos**, su reunión simulada y sus eventos `ZoomSimulator`.
  - 1 sesión **Programada**.
- La tabla `Asistencias` queda vacía: la calculará el motor de asistencia (Fase 8).
- La contraseña de demostración es única para todos los usuarios demo, solo para desarrollo. Está documentada en `database/seed/README.md` y se guarda únicamente como hash.
- La siembra es idempotente: no duplica si se ejecuta de nuevo. Se activa con `Database:SeedDemoData=true` (solo en Development).

## Protección contra bases equivocadas
- La cadena de conexión solo está en `appsettings.Development.json` (`ConnectionStrings:AulaCheckDb`).
- Al registrar el DbContext, la aplicación **falla** si el `Initial Catalog` no es exactamente `AulaCheckDB`.
- Las migraciones solo se aplican con `scripts/db-update.ps1`, que muestra el servidor y la base destino y aborta si no es `AulaCheckDB`.
