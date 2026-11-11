# QA – Fase 2: base de datos y dominio

- **Fecha:** 2026-11-11
- **Responsable:** qa-tester
- **Alcance:** validaciones reales de `AulaCheckDB` (estructura, unicidad, FK, cascadas, CHECK, seguridad, datos demo y aislamiento) y reglas de dominio nuevas (`SesionClase`, `Participacion`, `Asistencia`, `PasswordHasherService`).

## Entorno
- Windows 11 Pro 10.0.26200. SDK .NET 10 local (`scripts\dotnet.ps1`), configuración `Release`.
- SQL Server local `.` (MSSQLSERVER), autenticación de Windows. Base: **`AulaCheckDB`** (la única autorizada), con la migración `InicialAulaCheck` y los datos demo ya sembrados.
- Cadena de las pruebas: `Server=.;Database=AulaCheckDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Application Name=AulaCheck.Tests`, **sin siembra** y sin estrategia de reintentos.
- No se creó, migró ni eliminó ninguna base de datos. No se usaron `EnsureCreated`, `EnsureDeleted`, `Migrate` ni `database update`. No se ejecutó la API.

## Cómo se garantiza el aislamiento
1. Cada prueba de `AulaCheck.DatabaseTests` crea un `AulaCheckDbContext` nuevo y abre `BeginTransaction()`. **Nunca hay commit**: en `Dispose` se hace `Rollback()`, también si la prueba lanzó o esperaba una excepción.
2. Tras cada rollback, `Dispose` relee (solo lectura, conexión aparte) los conteos de las 13 tablas y falla si difieren de los iniciales.
3. Un `ICollectionFixture` toma los conteos antes de la primera prueba y los compara después de la última.
4. La colección es secuencial (`DisableTestParallelization = true`) para evitar bloqueos entre transacciones.
5. Antes de conectar, se verifica que el Initial Catalog sea exactamente `AulaCheckDB` y que `DB_NAME()` lo confirme.
6. El SQL directo (`ExecuteSqlRaw`/`ExecuteSqlInterpolated`) se ejecuta solo dentro de la transacción de la prueba. Las consultas a `sys.*` son de solo lectura.

## Compilación
`scripts\dotnet.ps1 build backend\AulaCheck.sln -c Release` → **0 advertencias, 0 errores**.

## Resultados por categoría – `AulaCheck.DatabaseTests` (116 casos)

| Categoría | Clase | Casos | Resultado |
|---|---|---|---|
| a. Estructura: esquemas `seguridad`/`academico`/`integracion`, 13 tablas, `InicialAulaCheck` aplicada, `GetPendingMigrations` vacío, modelo sin cambios pendientes (`HasPendingModelChanges`), índice filtrado, acción ON DELETE de 9 FK y solo 3 cascadas | `EstructuraTests` | 19 | ✅ 19/19 |
| b. Duplicados (2601/2627): Email, NumeroCuenta, EmailInstitucional, Matrícula, Asistencia, Participación (sesión, estudiante, entrada), ClaveIdempotencia, VinculoExterno (IdExterno y EntidadId), 2.ª ReunionVirtual por sesión, ReunionVirtual (proveedor, Id externo), Asignatura (código, sección, periodo), CodigoEmpleado; email con otras mayúsculas; mismo código en otra sección permitido | `DuplicadosTests` | 15 | ✅ 15/15 |
| c. Índice filtrado: dos estudiantes con UsuarioId NULL se aceptan; mismo UsuarioId se rechaza (nuevo y demo); hallazgo D-01 | `IndiceFiltradoYReingresosTests` | 4 | ✅ 4/4 |
| d. Reingresos: varias participaciones con distinta entrada, intervalos solapados aceptados por la base, DEMO-0002 con 3 intervalos (3–30, 35–60, 65–90) y tabla de intervalos de los 10 estudiantes demo | `IndiceFiltradoYReingresosTests` | 13 | ✅ 13/13 |
| e. FK (547): matrícula con estudiante o asignatura inexistente; borrar estudiante con matrículas (ExecuteDelete y SaveChanges); borrar asignatura con sesiones (nueva y demo); borrar sesión con reunión; borrar estudiante con eventos | `ClavesForaneasYCascadasTests` | 8 | ✅ 8/8 |
| f. Cascadas: borrar SesionClase de prueba → borra sus 3 participaciones; borrar Asistencia → borra sus 2 ajustes; borrar ReunionVirtual → borra sus eventos (la sesión se conserva) | `ClavesForaneasYCascadasTests` | 3 | ✅ 3/3 |
| g. CHECK (547) con SQL directo y límites tabulados: Rol, ToleranciaMinutos (−1/0/10/60/61), PorcentajeMinimo (−0.01/0/75/100/100.01/101), FinProgramado ≤ Inicio (−30, 0), FinReal < InicioReal, Estado de sesión, SalidaUtc − EntradaUtc (−1/0/+1 min), TipoEvento, Estado de matrícula, TipoEntidad, Resultado de sincronización, 5 rangos de Asistencias, EstadoNuevo de ajuste; hallazgo D-02 (6 casos) | `RestriccionesCheckTests` | 40 | ✅ 40/40 |
| h. Seguridad: ningún hash es la contraseña demo; formato Identity V3 (marcador 0x01, HMAC-SHA512, ≥ 100 000 iteraciones, sal ≥ 16 bytes, subclave de 32); hashes distintos por usuario; `Verify` true con la contraseña demo (los 10 usuarios) y false con otra, con mayúsculas y vacía | `SeguridadYDatosDemoTests` | 5 | ✅ 5/5 |
| i. Datos demo: usuarios y estudiantes con `[DEMO] ` y `@demo.aulacheck.test`; docentes `DEMO-D…`; asignaturas sección `DEMO` y periodo `2026-III`; los 2 eventos sin estudiante son de `SIM-P-9001` (sin correo y sin procesar); 24 identificados y procesados; ClaveIdempotencia determinista; proveedores solo `CanvasSimulator`/`ZoomSimulator` con Ids `SIM-…` | `SeguridadYDatosDemoTests` | 6 | ✅ 6/6 |
| j. Aislamiento: conteos iniciales = datos demo; lo insertado se ve dentro de la transacción y desaparece tras el rollback; rollback de una transacción independiente. Además: verificación en el `Dispose` de **cada** prueba y en el fixture de la colección | `AislamientoTests` + base + fixture | 3 | ✅ 3/3 |

## Resultados – `AulaCheck.UnitTests` (pruebas nuevas: 68 casos)

| Área | Casos | Resultado |
|---|---|---|
| `SesionClase`: fin > inicio (0, −1, −90 min rechazados; +1 tick aceptado), tolerancia −1/0/1/59/60/61, porcentaje −0.01/0/74.99/75/100/100.01/101, título vacío, `ConfigurarReglas`, ciclo Programada→EnCurso→Finalizada→Procesada, transiciones inválidas (iniciar dos veces, iniciar finalizada, finalizar sin iniciar, finalizar dos veces, fin real < inicio real sin cambiar el estado, fin = inicio permitido), `MarcarProcesada` (Programada/EnCurso lanzan, idempotente) | 32 | ✅ 32/32 |
| `Participacion.RegistrarSalida`: salida posterior, igual a la entrada, anterior (lanza sin cambiar), constructor con salida | 6 | ✅ 6/6 |
| `Asistencia`: rangos del constructor; `AjustarManualmente` crea el ajuste (estado anterior/nuevo, motivo recortado, usuario, fecha), marca `EsAjusteManual`, conserva el historial; exige motivo (null, vacío, espacios), máximo 500, estado distinto del actual, usuario > 0 y estado definido; fecha por defecto en UTC | 16 | ✅ 16/16 |
| `PasswordHasherService`: Hash/Verify, contraseñas incorrectas (mayúsculas, sin "!", espacio final), sal distinta en cada hash, contraseña vacía o nula al hacer el hash, hash vacío o corrupto → false sin lanzar, contraseña vacía → false | 14 | ✅ 14/14 |

## Regresión (pruebas de la Fase 1)
- `AulaCheck.UnitTests` previas (DI, enums, opciones de integración): 13/13 ✅. `AddInfrastructure` sigue funcionando con la persistencia registrada.
- `AulaCheck.IntegrationTests`: 16/16 ✅, incluido `/health` en Development (con cadena de conexión y siembra configuradas) y en Production (sin cadena). `/health` no consulta la base.
- Total de las 29 pruebas anteriores: **29/29 ✅**.

## Totales
`scripts\dotnet.ps1 test backend\AulaCheck.sln -c Release --no-build`

| Proyecto | Aprobadas | Fallidas | Omitidas | Total |
|---|---|---|---|---|
| AulaCheck.UnitTests | 81 | 0 | 0 | 81 |
| AulaCheck.IntegrationTests | 16 | 0 | 0 | 16 |
| AulaCheck.DatabaseTests | 116 | 0 | 0 | 116 |
| **Total** | **213** | **0** | **0** | **213** |

## Evidencia: conteos antes y después
Consulta de solo lectura (`SELECT COUNT(*)` por tabla, `sqlcmd -d AulaCheckDB`), antes de crear las pruebas y después de la ejecución final:

| Tabla | Antes | Después |
|---|---|---|
| seguridad.Usuarios | 10 | 10 |
| academico.Docentes | 2 | 2 |
| academico.Estudiantes | 10 | 10 |
| academico.Asignaturas | 3 | 3 |
| academico.Matriculas | 22 | 22 |
| academico.SesionesClase | 2 | 2 |
| academico.Participaciones | 12 | 12 |
| academico.Asistencias | 0 | 0 |
| academico.AjustesAsistencia | 0 | 0 |
| integracion.VinculosExternos | 13 | 13 |
| integracion.ReunionesVirtuales | 1 | 1 |
| integracion.EventosParticipante | 26 | 26 |
| integracion.Sincronizaciones | 0 | 0 |

Los conteos coinciden con los valores de la siembra demo. Las verificaciones automáticas por prueba y por colección tampoco detectaron diferencias.

## Defectos

### D-01 (severidad media) – Un segundo estudiante con el mismo UsuarioId desvincula en silencio al primero
- **Pasos:** en un mismo `AulaCheckDbContext`, crear un `Usuario` y un `Estudiante` con ese `UsuarioId` y guardarlos. Sin limpiar el rastreador, agregar otro `Estudiante` con el mismo `UsuarioId` y llamar a `SaveChanges()`.
- **Esperado:** `SqlException` 2601 por `UX_Estudiantes_UsuarioId`, o un rechazo del dominio. El primer estudiante conserva su cuenta.
- **Obtenido:** `SaveChanges()` no lanza ninguna excepción. Por la relación 1:1 `Usuario.Estudiante`, EF corrige el grafo y pone `UsuarioId = NULL` en el primer estudiante. Ambos se guardan y el índice único nunca se dispara. Si los objetos no están rastreados (contexto nuevo), la base sí rechaza el duplicado.
- **Evidencia:** `IndiceFiltradoYReingresosTests.Hallazgo_EfDesvinculaEnSilencioAlPrimerEstudianteSiAmbosEstanRastreados` (prueba de caracterización que pasa porque reproduce el comportamiento actual) frente a `Estudiantes_DosConElMismoUsuario_SeRechaza` (con `ChangeTracker.Clear()`, la base devuelve 2601).
- **Sospechoso:** `backend/src/AulaCheck.Infrastructure/Persistence/Configurations/Academico/EstudianteConfiguration.cs` (relación 1:1 `HasOne(Usuario).WithOne(Estudiante)`) y `Estudiante.AsociarUsuario`/constructor, que no verifican si el usuario ya pertenece a otro estudiante. Lo mismo aplica a `Docente`–`Usuario` (1:1).
- **Recomendación:** validar en el caso de uso o servicio de aplicación (Fase 3+) que el usuario no esté asociado antes de crear o asociar. Cuando se corrija, invertir la prueba de caracterización para que espere el rechazo.

### D-02 (severidad baja) – Los CHECK de enums aceptan variantes de mayúsculas y espacios finales
- **Pasos:** `INSERT INTO seguridad.Usuarios (..., Rol) VALUES (..., N'docente')` (o `N'DOCENTE'` o `N'Docente '`); `UPDATE integracion.EventosParticipante SET TipoEvento = N'ingreso'`.
- **Esperado:** 547 por `CK_Usuarios_Rol` / `CK_EventosParticipante_TipoEvento` (solo los valores canónicos).
- **Obtenido:** se aceptan. La intercalación de la base es insensible a mayúsculas y SQL Server ignora los espacios finales al comparar. EF los lee como el valor canónico (`RolUsuario.Docente`), así que la aplicación no falla, pero la tabla puede contener valores no canónicos.
- **Evidencia:** `RestriccionesCheckTests.Hallazgo_CheckDeRolAceptaVariantesDeMayusculasYEspaciosFinales` (3 casos), `Hallazgo_CheckDeTipoEventoAceptaMinusculas` y `Hallazgo_LecturaConEfDeUnRolNoCanonico` (2 casos).
- **Sospechoso:** los `HasCheckConstraint` de enums en `Persistence/Configurations/**` (p. ej. `[Rol] IN (N'Docente', N'Estudiante')`).
- **Recomendación (opcional):** usar una comparación binaria en el CHECK, p. ej. `[Rol] COLLATE Latin1_General_BIN2 IN (...)`, y añadir `AND DATALENGTH([Rol]) = DATALENGTH(RTRIM([Rol]))` si se quieren excluir los espacios finales. Hoy solo es alcanzable con SQL directo, porque el dominio y EF siempre escriben el nombre canónico.

## Observaciones
1. **IDENTITY avanzado.** El rollback no revierte los valores IDENTITY consumidos (comportamiento estándar de SQL Server). Tras las ejecuciones, `IDENT_CURRENT` avanzó; por ejemplo, Usuarios pasó de 10 a 55 y SesionesClase de 2 a 77. Los conteos y los datos no cambiaron, pero las filas nuevas tendrán Ids con huecos. No se ejecutó `DBCC CHECKIDENT` porque modificaría la base y no estaba autorizado. Si el coordinador quiere Ids contiguos, debe decidirlo explícitamente.
2. **Solapamientos.** La base acepta intervalos de conexión solapados del mismo estudiante si la entrada es distinta. Solo impide la misma entrada. El motor de asistencia (Fase 8) debe fusionar los solapamientos al calcular minutos y reconexiones (`Participaciones_IntervalosSolapadosConDistintaEntrada_LaBaseLosAcepta`).
3. **Sesión con reunión.** No se puede borrar una sesión que tiene una `ReunionVirtual` (FK NO ACTION); primero hay que borrar la reunión. Es coherente con el modelo, pero conviene tenerlo en cuenta en Fase 3+.
4. **`MarcarProcesada` es idempotente** (se acepta en estado `Procesada`). `Finalizar` acepta `FinReal == InicioReal`. Ambos casos son coherentes con el CHECK `FinRealUtc >= InicioRealUtc`.
5. **Ejecución secuencial.** Las pruebas de base son secuenciales y tardan unos 3 s. Comparten la base demo, así que no deben ejecutarse mientras otro proceso escribe en `AulaCheckDB`, porque la verificación de conteos podría dar falsos positivos.
6. **Requisito.** `AulaCheck.DatabaseTests` requiere que `AulaCheckDB` exista con los datos demo. En una máquina sin la base, esas pruebas fallan (no se omiten).
