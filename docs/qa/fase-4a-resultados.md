# QA – Fase 4 (parte A): usuarios desactivados, cierre de sesión y revocación

- **Fecha:** 2026-11-11
- **Responsable:** qa-tester
- **Alcance:** validación de sesión en cada petición autenticada (`ValidacionSesion`, `SesionService`, `SesionesRepository`), claim `sst` (`JwtTokenService`), `POST /api/auth/logout`, `POST /api/auth/logout-all`, `Usuario.RotarSelloSeguridad`, `TokenRevocado`, tabla `seguridad.TokensRevocados` y columna `Usuarios.SelloSeguridad`. Regresión completa de la Fase 3 (RBAC, tokens inválidos, logs).
- **Fuente de verdad:** `docs/contrato-api.md`, sección "Fase 4 (parte A)", que sustituye dos precisiones de la Fase 3 ("Usuario desactivado con un token vigente" y "Cierre de sesión: solo local").

## Entorno y restricciones respetadas
- Windows 11 Pro. SDK .NET 10 local (`scripts\dotnet.ps1`), configuración `Release`.
- SQL Server local `.` con autenticación de Windows. Única base usada: **`AulaCheckDB`**, con las migraciones `InicialAulaCheck`, `Fase3SeguridadYRoles` y `Fase4SesionesYRevocacion` ya aplicadas y 11 usuarios demo.
- No se crearon bases ni se ejecutaron migraciones. No se cambió el modo de recuperación (sigue en `FULL`).
- La API se hospedó solo en memoria (`WebApplicationFactory`/TestServer). No se abrió ningún puerto.
- Clave JWT de PRUEBA (`TokensDePrueba.ClaveBase64`). No se leyó `appsettings.Development.local.json`.
- **Usuarios demo:** solo recibieron logins correctos y lecturas. No se rotó su sello, no se revocaron sus tokens, no se desactivaron y no recibieron contraseñas incorrectas. El fixture E2E lo verifica al terminar (ver "Integridad").
- Logout, logout-all, desactivación y filas de `TokensRevocados` se hicieron solo con usuarios **temporales** (`qa-<guid>@qa.aulacheck.test`, `[QA] Temporal E2E`).
- No se modificó código de producción. Solo se escribió en `backend/tests/**` y en este archivo.

## Cómo se protegió `AulaCheckDB` (cambios de la Fase 4)
1. **Fixture E2E** (`E2E/AulaCheckDbE2EFixture.cs`):
   - La lista fija de tablas pasa de 13 a **14** (`seguridad.TokensRevocados`). Los conteos inicial y final deben coincidir.
   - **Limpieza en orden por la FK NO ACTION:** `BorrarUsuarioTemporalAsync` y `BorrarRestosQaAsync` borran **primero** las filas de `TokensRevocados` del usuario temporal y **después** el usuario. Cada prueba lo hace en `finally`, aunque falle, y el fixture borra cualquier resto antes y después de la colección.
   - **Nueva comprobación:** guarda `Id|Activo|SelloSeguridad` de todos los usuarios que no son [QA] al empezar y exige que sea idéntico al terminar.
   - Las sentencias de escritura nuevas (`CambiarActivoQaAsync`, `InsertarTokenRevocadoQaAsync`) exigen en el `WHERE` el dominio `@qa.aulacheck.test` **y** el prefijo `[QA] `, y fallan si no afectan exactamente a 1 fila.
2. **DatabaseTests:** siguen con una transacción y rollback por prueba. La lista de tablas de los conteos también pasa a 14.
3. **Integración con fakes:** `FakeApiFactory` ya no toca la base (ver el fallo previo F-A más abajo).

## Compilación
`scripts\dotnet.ps1 build backend\AulaCheck.sln -c Release` → **0 advertencias, 0 errores**.

## Totales
`scripts\dotnet.ps1 test backend\AulaCheck.sln -c Release --no-build`

| Proyecto | Antes (línea base, código Fase 4 + pruebas Fase 3) | Ahora: aprobadas | Fallidas | Omitidas | Total |
|---|---|---|---|---|---|
| AulaCheck.UnitTests | 175 ok / **10 fallan** / 185 | 259 | 0 | 0 | 259 |
| AulaCheck.DatabaseTests | 136 ok / **2 fallan** / 138 | 164 | 0 | 0 | 164 |
| AulaCheck.IntegrationTests | 145 ok / **34 fallan** / 179 | 291 | 0 | 0 | 291 |
| **Total** | 456 ok / **46 fallan** / 502 | **714** | **0** | **0** | **714** |

- Nuevas pruebas: Unit +74, Database +26 y Integration +112 (99 con fakes y 13 E2E). En total, **212**.
- Las E2E (30 casos) se repitieron 3 veces más y las de concurrencia 5 veces: todas en verde.

## Fallos previos: análisis y arreglo (46, ninguno sin explicar)
La línea base se ejecutó con el código de producción de la Fase 4 y las pruebas de la Fase 3, sin cambios.

| # | Pruebas | Cant. | Síntoma | Causa | Arreglo |
|---|---|---|---|---|---|
| U-1 | `UnitTests.JwtTokenServiceTests` (todas las que emiten un token: Docente_ClaimsExactos, Estudiante_..., SinPerfil ×2, Tiempos ×2, Jti_EsUnico, Cabecera, Firma, ClaveUtf8) | 10 | `ArgumentException: El sello de seguridad del usuario es obligatorio` | `DatosToken` se construía sin `SelloSeguridad` (queda en `Guid.Empty`) y el emisor ahora lo rechaza. Es un cambio intencional del contrato. | El helper `Datos()` fija un sello. `Docente_ClaimsExactos` espera `sst` y su valor; `SinPerfil` espera 11 claims. Se agregó una regresión: un `DatosToken` "estilo Fase 3" lanza la excepción. |
| D-1 | `DatabaseTests.EstructuraTests.ExistenLas13TablasEnSusEsquemas` | 1 | Esperado 13, real 14 | La migración agregó `seguridad.TokensRevocados`. | Pasa a `ExistenLas14TablasEnSusEsquemas`; `BaseDePruebas.Tablas` incluye la tabla nueva (también en los conteos de aislamiento y en `AislamientoTests`). |
| D-2 | `DatabaseTests.EstructuraTests.LasMigracionesInicialYFase3EstanAplicadas` | 1 | Esperado 2, real 3 | La migración `Fase4SesionesYRevocacion` está aplicada. | Pasa a `LasMigracionesInicialFase3YFase4EstanAplicadas` (3 migraciones, en orden). |
| F-A | `PermisosTests` (matriz: 12 filas autenticadas; Me_Docente, Me_Estudiante, Me_SinFicha ×3, Listados ×4, Usuarios_Admin) y `LogsSegurosTests` ×3 | 25 | **401** donde se esperaba 200/403 | `FakeApiFactory` no reemplazaba `ISesionesRepository`. En Development se usó el `SesionesRepository` REAL con la cadena de `appsettings.Development.json`: la validación de sesión **consultó AulaCheckDB** (solo lectura: `SELECT Id, Activo, SelloSeguridad` de los usuarios demo 1–6, que comparten Id con los usuarios falsos). El `sst` del token (sello aleatorio del usuario falso) no coincidía con el del demo → `SelloNoCoincide` → 401. El coordinador anticipaba 500 aquí. En este equipo la base es accesible, así que el resultado fue 401 (el 500 solo aparece en Production, ver F-C). | `SesionesFalsas` (nuevo, `Soporte/SesionesFalsas.cs`): un `ISesionesRepository` en memoria sobre `DatosFalsos`, registrado en `FakeApiFactory`. Ya no hay ninguna consulta a la base desde las pruebas con fakes. |
| F-B | `PermisosTests.UnTokenCreadoConLaClaveDePrueba_EsAceptado`, `PermisosTests.RolConOtraGrafia_403` ×4, `TokensInvalidosTests.Control_TokenValidoDeAdministrador_200`, `TokensInvalidosTests.Expirado_DentroDelClockSkew_SeAcepta` | 7 | 401 | `TokensDePrueba.Crear` no ponía `sst`: `SinSello` → 401 (sin consultar la base). | `TokensDePrueba.Crear` incluye `sst` = `DatosFalsos.SelloInicial(sub)`, un sello **determinista** que tienen los usuarios falsos fijos 1–6. Nuevos parámetros: `sst`, `sinSst`, `jti` y `sinJti`. |
| F-C | `OpenApiYRutasTests.Production_ArrancaConLaClaveDePruebaYLaSeguridadFunciona` | 1 | **500** donde se esperaba 403 | En Production no hay cadena de conexión. Para validar la sesión se resuelve `SesionService` → `SesionesRepository` → `AulaCheckDbContext`, y eso falla al construirse (aunque el token no tenga `sst`). | Mismo arreglo que F-A (el fake se hereda en `WithWebHostBuilder`). |
| E-1 | `E2E.AulaCheckDbE2ETests.UsuarioTemporalDesactivadoConTokenVigente_Me401` | 1 | `/api/estudiantes/me/matriculas` devolvía 401 y la prueba esperaba 200 | La prueba codificaba la precisión de la Fase 3 ("los demás endpoints confían en el token hasta su exp"), que el contrato de la Fase 4 sustituye. | Ahora exige 401 con ProblemDetails y `WWW-Authenticate` también en matrículas. |

Total: 10 + 2 + 25 + 7 + 1 + 1 = **46**. Ninguno se debe a un defecto de producción: todos se deben al cambio de contrato o a infraestructura de prueba que había que adaptar.

## Resultados por categoría

### 1. Unitarias (`AulaCheck.UnitTests`, +74)
- **`SesionServiceTests` (45):**
  - Caso válido y motivos de rechazo:
    - `UsuarioInexistente`: Id ≤ 0 sin ir a la base, o el usuario no existe.
    - `UsuarioInactivo`: prevalece sobre un sello distinto.
    - `SinSello`: null, vacío, espacios, texto no GUID, `Guid.Empty` o GUID truncado, siempre **sin consultar la base**.
    - `SelloNoCoincide`: no consulta los revocados.
    - `SinJti`: null, vacío, espacios o 65 caracteres, sin consultar la base.
    - `TokenRevocado`.
  - Límite del `jti`: 64 caracteres son válidos. El `sst` se acepta en los formatos D, N, B y en mayúsculas (observación O-4).
  - Una excepción del repositorio se **propaga**: no se convierte en un rechazo.
  - `CerrarSesionAsync`:
    - Guarda el `jti`, el usuario, `exp` (con `Kind` Utc) y la fecha de revocación.
    - El corte de limpieza es `ahora − ClockSkew`. Con una tolerancia negativa usa 0.
    - Rechaza un `jti` o un usuario no válidos sin tocar el repositorio.
    - El log 1101 incluye el `UsuarioId` y nunca el `jti`.
  - `CerrarTodasAsync`: rota el sello (el token anterior pasa a `SelloNoCoincide`). Con un usuario inexistente o un Id ≤ 0 devuelve `false`.
  - Constructor con argumentos nulos.
- **`SesionesDominioTests` (17):**
  - `Usuario`:
    - Un usuario nuevo tiene un sello distinto de `Guid.Empty` y distinto al de otros usuarios (100).
    - `RotarSelloSeguridad` cambia el sello (50 rotaciones sin repetir) y no cambia ningún otro campo.
    - `Desactivar` y `Activar` no rotan el sello.
  - `TokenRevocado`:
    - Datos válidos; `jti` de 64 caracteres.
    - Rechaza un `jti` null, vacío o con espacios, o de 65 caracteres (`ParamName` = `jti`), y un usuario ≤ 0.
    - Recorta los espacios del `jti` (O-3).
    - `EstaVencido` es estricto.
- **`JwtTokenServiceTests` (+8):**
  - `sst` = sello en formato D para los 3 roles.
  - Sellos distintos producen un `sst` distinto. El mismo sello se repite en varios tokens y el `jti` no.
  - `Guid.Empty` y `DatosToken` sin sello → `ArgumentException`. Con una clave corta prevalece el error de clave.
- **`AuthServiceTests` (+4):** el login emite el sello actual del usuario (3 roles) y, después de una rotación, el sello nuevo.

### 2. Integración con fakes (`Auth/ValidacionSesionTests`, 99)
Endpoints protegidos: `GET /api/auth/me`, `GET /api/usuarios`, `GET /api/docentes/me/asignaturas`, `GET /api/estudiantes/me/matriculas`, `POST /api/auth/logout` y `POST /api/auth/logout-all`.
- **Control (6):** con una sesión válida, cada endpoint responde 200, o 204 en logout y logout-all.
- **Sesión inválida → 401 en los 6 endpoints (60 = 10 escenarios × 6):**
  - Escenarios:
    - token sin `sst` (anterior a la Fase 4);
    - `sst` distinto, no GUID, `Guid.Empty` o vacío;
    - `jti` revocado;
    - sin `jti` o con un `jti` de 65 caracteres;
    - usuario inactivo;
    - usuario inexistente.
  - En cada caso se verifica el ProblemDetails ("Se requiere un token de acceso válido.") y `WWW-Authenticate: Bearer` sin `error_description`.
  - También se verifica que el 401 **no tuvo efectos**: no se revocó nada ni se rotó el sello.
- Logout y logout-all:
  - sin token → 401 sin efectos;
  - con un token basura o firmado con otra clave → 401;
  - con GET → 405.
- **Logout** (fakes):
  - 204 sin cuerpo; la revocación guarda el `jti` y la `exp` del token.
  - El mismo token da 401 en `/me`, en matrículas y en un segundo logout. Otro token del mismo usuario sigue en 200.
  - No rota el sello. Si la petición trae un cuerpo JSON, se ignora y responde 204.
- **Logout-all** (fakes): 204; los dos tokens dan 401, y un segundo logout-all con el otro token también. No usa la lista de revocados. Un login nuevo lleva el `sst` nuevo y responde 200.
- Usuario reactivado: el token vuelve a servir.
- **Endpoints anónimos sin consultas a la base:**
  - Se probaron `/health`, `POST /api/auth/login`, `/openapi/v1.json` y `/swagger/index.html` con 5 variantes de token: válido, `sst` distinto, sin `sst`, basura y sin token.
  - El fake contó **0 llamadas** al repositorio.
  - Control: `/me` hace exactamente 1 consulta de estado y 1 de revocados. Con 5 peticiones protegidas hay 5 y 5.
  - Un token sin `sst` se rechaza con 0 consultas.
- **Fallo de la base → 500, nunca 401:**
  - Si el repositorio lanza una excepción, cada uno de los 6 endpoints responde **500** con ProblemDetails, sin `WWW-Authenticate` y sin el mensaje interno.
  - Mientras tanto, `/health` y `login` (con token) responden 200, y una petición sin token a `/me` responde 401.
  - Si falla solo la escritura, logout y logout-all responden 500 (no 204) y la sesión sigue siendo válida.
- **Logs:** el rechazo registra `UsuarioId` y `Motivo=SelloNoCoincide`, sin el token ni su firma.
- **RBAC de logout y logout-all (8):** anónimo → 401. Administrador, Docente y Estudiante → 204.

### 3. RBAC de regresión
La matriz completa de la Fase 3 (`PermisosTests.MatrizDePermisos`, 24 casos), las respuestas de `/me`, los listados, todos los casos de token inválido (`TokensInvalidosTests`), `LogsSegurosTests` y `OpenApiYRutasTests` pasan **sin cambiar ninguna expectativa**, ahora con tokens que llevan `sst`.

### 4. Base de datos (`DatabaseTests/SesionesYRevocacionTests`, +26, transacción con rollback)
- **Estructura:**
  - `SelloSeguridad`: `uniqueidentifier NOT NULL DEFAULT (newid())`.
  - Columnas, tipos y valores por defecto de `TokensRevocados` (`Jti` nvarchar(64), `RevocadoEnUtc` con `sysutcdatetime()`).
  - Índices `PK`, `UX_TokensRevocados_Jti` (único), `IX_..._UsuarioId_ExpiraEnUtc` (en ese orden) e `IX_..._ExpiraEnUtc`.
  - FK `FK_TokensRevocados_Usuarios_UsuarioId` = `NO_ACTION`, agregada a la teoría de FKs. Siguen siendo solo 3 en cascada.
  - La tabla está vacía. Los 11 usuarios existentes tienen sellos distintos y no vacíos.
- **Restricciones:**
  - Un INSERT manual sin sello recibe un GUID; un sello NULL → 515.
  - `jti` duplicado → 2601, también entre usuarios distintos.
  - Usuario inexistente → 547.
  - No se puede borrar un usuario con tokens (547, NO ACTION); sí se puede si antes se borran sus tokens.
  - `jti` de 65 caracteres → 2628.
- **`SesionesRepository` real** (instanciado por reflexión dentro de la transacción de la prueba):
  - Estado de sesión: activo, inactivo e inexistente.
  - La revocación es idempotente (1 fila).
  - La limpieza borra solo `ExpiraEnUtc < corte` **del mismo usuario**: conserva la fila con `ExpiraEnUtc` igual al corte y las de otros usuarios.
  - La rotación cambia solo el sello y solo del usuario indicado; con un usuario inexistente devuelve `false`.

### 5. E2E contra AulaCheckDB (`E2E/SesionesE2ETests`, 13, solo usuarios temporales)
- **Usuario desactivado** (×3 roles):
  - Login 200 y `UPDATE Activo=0` por SQL.
  - La siguiente petición a **cada uno de los 6 endpoints** devuelve 401 inmediatamente.
  - Ni logout ni logout-all tienen efecto: no crean filas ni cambian el sello.
  - Al reactivarlo, el mismo token vuelve a dar 200 (el sello no cambió).
- **Logout:**
  - 204 sin cuerpo. El token da 401 en `/me` y en matrículas, y un segundo logout da 401.
  - El token de otro login sigue en 200.
  - Hay exactamente 1 fila con el `jti`, el `UsuarioId` y la `ExpiraEnUtc` del token (igual a `exp`) y `RevocadoEnUtc` dentro de la ventana de la prueba. El sello no cambia.
- **Logout-all:**
  - 204; el sello cambia en la base y `TokensRevocados` queda sin filas del usuario.
  - Los 2 tokens dan 401 en los 4 GET.
  - Un login nuevo lleva el sello nuevo y responde 200.
  - El token de un usuario demo (solo login y lectura) sigue en 200.
- **Reinicio de la API** (3): con una instancia de `WebApplicationFactory` se hace el logout, el logout-all o la desactivación; la instancia **se destruye** y se crea **una nueva** (host, contenedor y memoria nuevos).
  - Después del logout: el token revocado da 401 y el válido da 200.
  - Después de la desactivación: 401, con una segunda instancia nueva. Al reactivarlo, con una tercera instancia: 200.
  - Después del logout-all: los dos tokens dan 401 y un login nuevo da 200.
- **Concurrencia:**
  - 16 logouts simultáneos con el MISMO token: todos dan 204 o 401, **ningún 500**, y hay **exactamente 1 fila**. Ver D-1 sobre los logs.
  - 16 logout-all simultáneos con 4 tokens del usuario: ningún 500, ningún log de nivel Error, y los 4 tokens quedan inválidos. Un login nuevo funciona.
  - 40 GET `/me` simultáneos (2 tokens) junto con 1 logout-all: ningún 500 ni log de nivel Error; el logout-all responde 204. Después, 20 peticiones con ambos tokens dan **todas 401**.
- **Limpieza de vencidos:**
  - Datos insertados para el usuario temporal: uno vencido hace 10 min (más allá del ClockSkew), uno vencido hace 10 s (dentro del ClockSkew) y uno vigente. Otro usuario temporal tiene uno vencido.
  - Después del logout se eliminó **solo** el vencido más allá del ClockSkew. Se conservaron el de dentro de la tolerancia, el vigente y el del otro usuario, y se agregó el del token.
- **Integridad intermedia:** sellos y estado de los usuarios no [QA] sin cambios, y 0 filas de `TokensRevocados` de usuarios no [QA].

## Defectos

### D-1 (severidad baja; observabilidad y exposición menor en logs): un logout concurrente con el mismo token registra 15 errores de base de datos que incluyen el `jti`
- **Pasos:** login de un usuario temporal y 16 `POST /api/auth/logout` simultáneos con el mismo token (`SesionesE2ETests.Concurrencia_LogoutsSimultaneosConElMismoToken_...`, con `--logger "console;verbosity=detailed"`).
- **Resultado esperado:**
  - La carrera se resuelve como éxito idempotente (así está diseñada) sin registrar errores.
  - Los logs no incluyen el `jti`. Así lo hacen los logs propios de `SesionService` y `ValidacionSesion`, que solo registran `UsuarioId` y el motivo.
- **Resultado obtenido:**
  - Las respuestas son correctas: 204 o 401, ningún 500, 1 fila.
  - Pero EF Core registra **15 entradas de nivel Error**, una por petición perdedora: `Microsoft.EntityFrameworkCore.Update`, EventId 10000, "An exception occurred in the database while saving changes...". La excepción adjunta dice: `Cannot insert duplicate key row in object 'seguridad.TokensRevocados' with unique index 'UX_TokensRevocados_Jti'. The duplicate key value is (1ff3ab479ef349e58728fada50fcdaf6).`
  - Las **15 de 15** contienen el `jti` del token.
  - Ocurre de forma reproducible (5 de 5 ejecuciones).
- **Código sospechoso:** `backend/src/AulaCheck.Infrastructure/Repositories/SesionesRepository.cs`, `RevocarAsync`: comprobación `AnyAsync` y después `SaveChangesAsync` con `catch (DbUpdateException) when (EsViolacionDeUnicidad(ex))`. EF registra el error **antes** de que el `catch` lo trate como éxito.
- **Impacto:**
  - Un cliente que reintenta el logout (o un doble toque en la app) genera errores falsos en los logs y posibles alertas.
  - El `jti` no es secreto ni permite autenticarse, pero queda en los logs en contra del criterio del resto de la fase.
- **Sugerencias para backend-dev o sql-specialist:**
  - Insertar con una sentencia atómica que no falle por duplicado, p. ej. `INSERT ... SELECT ... WHERE NOT EXISTS (... WITH (UPDLOCK, HOLDLOCK))`.
  - O bien filtrar o bajar el nivel de `Microsoft.EntityFrameworkCore.Update` solo para este caso.
- **Cobertura actual:** la prueba E2E exige que **todos** los errores registrados durante la ráfaga sean de `UX_TokensRevocados_Jti`, de modo que cualquier otro error haría fallar la prueba. Además deja constancia del conteo en la salida. Cuando se corrija, se puede endurecer para exigir 0 errores.

No se encontraron defectos funcionales: todas las reglas del contrato de la Fase 4 (parte A) se cumplen.

## Integridad final de `AulaCheckDB`
Medida con `database\verificacion\huella-datos.sql` (`sqlcmd`, solo lectura) antes de cualquier ejecución y después de la última, que incluyó la suite completa, 3 repeticiones de las E2E y 5 de las de concurrencia:

| Verificación | Inicial | Final |
|---|---|---|
| Huella de las 13 tablas (filas + checksum) | ver abajo | **idéntica** (`diff` sin diferencias) |
| `seguridad.TokensRevocados` | 0 filas | **0 filas** |
| Usuarios `[QA]` / `@qa.aulacheck.test` | 0 | **0** |
| Usuarios | 11 | 11 |
| `Id, Email, Activo, SelloSeguridad, BloqueadoHastaUtc` de los 11 usuarios | capturado | **idéntico** (ningún sello demo rotado ni usuario desactivado) |
| `IntentosFallidosConsecutivos <> 0` | 0 | 0 |
| Modo de recuperación | FULL | FULL |
| Migraciones aplicadas | 3 | 3 |

Huella (inicial = final): Usuarios 10 filas (la consulta excluye `admin%`) -1058434660 · Docentes 2 / 13104 · Estudiantes 10 / 1924037046 · Asignaturas 3 / -1922688881 · Matriculas 22 / 1515776 · SesionesClase 2 / -122346049 · Participaciones 12 / 1518720413 · Asistencias 0 · AjustesAsistencia 0 · VinculosExternos 13 / 1882919489 · ReunionesVirtuales 1 / -1242284715 · EventosParticipante 26 / -1630729439 · Sincronizaciones 0 · TokensRevocados 0.

Único cambio esperado, que la huella excluye: `UltimoAccesoUtc` de docente01, estudiante01 y admin (logins correctos de las E2E).

## Observaciones
- **O-1 (baja): las rutas que no tienen un endpoint también validan la sesión.** Una petición con token a una ruta inexistente (404) hace **2 consultas** a la base (prueba `Observacion_RutaInexistenteConToken_404_YConsultaLaBase`). Con la base caída, esa ruta responde **500** con token y 404 sin token.
  - **Causa:** `ValidacionSesion.OnTokenValidatedAsync` solo omite los endpoints con `IAllowAnonymous`. Cuando `GetEndpoint()` es null (404) no los omite, y tampoco los endpoints de rechazo 405/415.
  - **Sugerencia:** omitir también esos casos, con el mismo criterio que `EsAccionDeControlador` de la política de reserva. No es un requisito del contrato.
- **O-2 (corregida en las pruebas):** antes del arreglo F-A, la suite "con datos falsos" consultaba en realidad AulaCheckDB (solo lectura, usuarios demo 1–6) cada vez que validaba un token.
  - `AulaCheckApiFactory`, que usa servicios reales en Development, seguiría haciéndolo si alguna prueba futura enviara un token a un endpoint protegido. Hoy ninguna lo hace: solo prueban `/health`, OpenAPI y rutas.
- **O-3 (baja, no explotable hoy):** `TokenRevocado` recorta los espacios del `jti` (`Guard.Texto`), pero `ValidarAsync` y `EstaRevocadoAsync` buscan el `jti` sin recortar. Un `jti` con espacios al inicio o al final quedaría revocado con otro valor y seguiría siendo válido. La API solo emite `jti` hexadecimales de 32 caracteres, así que no ocurre. Convendría no recortar o normalizar igual en ambos lados.
- **O-4:** el `sst` se compara como GUID, así que se aceptan los formatos N, B y mayúsculas, además del D que se emite. Es inocuo porque el claim va firmado.
- **O-5 (contrato):** la sección "Datos" dice que se eliminan los registros con `ExpiraEnUtc < ahora`. La implementación usa `ahora − ClockSkew` (30 s), que es más correcto: un token se acepta hasta 30 s después de su `exp`, así que su revocación debe durar al menos ese margen. Está verificado en las unitarias, en la base de datos y en E2E. Se sugiere ajustar la redacción del contrato.
- **O-6 (diseño):** un logout o logout-all con un usuario **inactivo** responde 401 y no revoca nada, así que al reactivarlo los tokens anteriores vuelven a servir. Coincide con el contrato ("al reactivarlo, el token vuelve a servir"). Si se quiere que reactivar no recupere las sesiones, habría que rotar el sello al desactivar.
- **O-7 (alcance de la prueba de reinicio):** el "reinicio" se simula destruyendo la instancia de `WebApplicationFactory` y creando otra nueva (host, contenedor de DI y memoria nuevos) dentro del mismo proceso del ejecutor de pruebas. Basta para demostrar que el estado vive en la base y no en memoria. No se arrancó la API como proceso aparte para no abrir puertos.
- **O-8 (concurrencia de logout-all):** la rotación es "el último gana" (un solo `UPDATE`). Las 16 rotaciones simultáneas no produjeron 500 ni errores. Un login que se complete entre dos rotaciones puede quedar invalidado por la siguiente, lo cual es aceptable para "cerrar todas las sesiones".
- **Cobertura no automatizada:** no se probó la expiración real de un token revocado dentro de la ventana del ClockSkew, porque requiere esperar más de 60 min o manipular el reloj del host. El corte de la limpieza sí está cubierto con el reloj falso (unitarias) y con fechas controladas (base de datos y E2E).
