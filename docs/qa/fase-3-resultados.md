# QA – Fase 3: autenticación JWT, roles y regresiones de la base

- **Fecha:** 2026-11-11
- **Responsable:** qa-tester
- **Alcance:** `AuthService`, reglas de bloqueo de `Usuario`, `JwtTokenService`, validadores de opciones, API (`/api/auth/login`, `/api/auth/me`, endpoints de verificación, rate limiting, OpenAPI), logs seguros, pruebas end to end contra `AulaCheckDB` y regresiones de los defectos D-01 y D-02 (Fase 2) y D-03 y D-04 (Fase 3, ya corregidos).
- **Fuente de verdad:** `docs/contrato-api.md` (secciones "Fase 3" y "Precisiones").

## Entorno
- Windows 11 Pro 10.0.26200. SDK .NET 10 local (`scripts\dotnet.ps1`), configuración `Release`.
- SQL Server local `.` con autenticación de Windows. Base: **`AulaCheckDB`** (única autorizada), con las migraciones `InicialAulaCheck` y `Fase3SeguridadYRoles` aplicadas y 11 usuarios demo.
- La API se hospedó solo en memoria (`WebApplicationFactory`/TestServer). **No se abrió ningún puerto** ni se ejecutó `run-api.ps1`.
- **Clave JWT:** todas las pruebas usan una clave de PRUEBA propia (64 bytes deterministas, `TokensDePrueba.ClaveBase64`; o 32 bytes aleatorios en las unitarias), inyectada por configuración en memoria con la máxima prioridad. No se leyó ni se copió `appsettings.Development.local.json`. La prueba `ArranqueSinClaveTests` (Development con clave vacía → no arranca) confirma que la configuración en memoria anula el archivo local.
- No se crearon bases, no se ejecutaron migraciones, `EnsureCreated`/`EnsureDeleted` ni cambios del modo de recuperación (`AulaCheckDB` sigue en `FULL`).
- **Usuarios demo:** solo recibieron la contraseña correcta (`DemoDataSeeder.DemoPassword`). Su único cambio es `UltimoAccesoUtc` (docente01, estudiante01 y admin), por el login exitoso.

## Cómo se protegió `AulaCheckDB`
1. `AulaCheck.DatabaseTests`: igual que en la Fase 2 (transacción con rollback por prueba y comprobación de conteos en cada `Dispose` y en el fixture de la colección).
2. Pruebas E2E (`AulaCheck.IntegrationTests/E2E`):
   - Crean usuarios **temporales** propios (`qa-<guid>@qa.aulacheck.test`, nombre `[QA] Temporal E2E`), con su propia contraseña aleatoria, y los **borran en `finally`**.
   - El borrado solo procede si el usuario tiene el dominio de QA **y** el prefijo `[QA] `.
   - El fixture de la colección borra cualquier resto de QA antes y después, y falla si los conteos de las 13 tablas difieren de los iniciales.
3. **Exclusión mutua entre proyectos:** `dotnet test` sobre la solución ejecuta los proyectos en paralelo. Las E2E confirman filas temporales, lo que daría falsos positivos en las verificaciones de conteo de `DatabaseTests`. Por eso ambos proyectos toman un bloqueo exclusivo:
   - Es un archivo abierto con `FileShare.None` + `DeleteOnClose` en `backend/tests/AulaCheck.DatabaseTests/obj/aulacheckdb-pruebas.lock` (ignorado por Git).
   - Se borra al cerrarse y el sistema operativo lo libera si el proceso termina.
   - Verificado: tras la ejecución el archivo no existe.

## Compilación
`scripts\dotnet.ps1 build backend\AulaCheck.sln -c Release` → **0 advertencias, 0 errores**.

## Totales
`scripts\dotnet.ps1 test backend\AulaCheck.sln -c Release --no-build`

| Proyecto | Aprobadas | Fallidas | Omitidas | Total |
|---|---|---|---|---|
| AulaCheck.UnitTests | 185 | 0 | 0 | 185 |
| AulaCheck.IntegrationTests | 179 | 0 | 0 | 179 |
| AulaCheck.DatabaseTests | 138 | 0 | 0 | 138 |
| **Total** | **502** | **0** | **0** | **502** |

(Fase 2: 81 + 16 + 116 = 213. Nuevas o modificadas en la Fase 3: 289 netas. Ejecución final tras las correcciones de D-03 y D-04, con las pruebas de regresión incluidas.)

## Resultados por categoría

### 1. Pruebas existentes actualizadas
| Cambio | Resultado |
|---|---|
| `DomainEnumsTests`: `RolUsuario` incluye `Administrador = 3` | ✅ |
| `AulaCheckApiFactory`: ahora deriva de `ApiFactoryBase`, que inyecta `Jwt:SigningKey` de prueba. Development y Production arrancan (las 4 pruebas de Production fallaban por falta de clave). | ✅ 16/16 pruebas previas |
| `EstructuraTests`: exactamente 2 migraciones aplicadas, en orden `InicialAulaCheck` → `Fase3SeguridadYRoles`; sin migraciones pendientes ni cambios de modelo sin migrar | ✅ |
| Conteos: 11 usuarios (`AislamientoTests`, `SeguridadYDatosDemoTests`); 2 docentes, 8 estudiantes y 1 administrador (`admin@demo.aulacheck.test`); ningún usuario `[QA]`/`@qa.aulacheck.test` | ✅ |
| `Usuario_RolInvalido_SeRechaza`: `Administrador` pasó a ser válido; se reemplazó por `Admin` | ✅ |

### 2. Regresiones de la Fase 2

**D-01 – Corregido (10 casos, `IndiceFiltradoYReingresosTests.Regresion_D01_*`):**

| Caso | Esperado | Resultado |
|---|---|---|
| Dos estudiantes con el mismo `UsuarioId`, **rastreados en el mismo contexto** | `DbUpdateException` → `SqlException` **2601** (`UX_Estudiantes_UsuarioId`); el primero conserva su `UsuarioId` en memoria y en la base | ✅ |
| Lo mismo con dos **docentes** | 2601 (`UX_Docentes_UsuarioId`); el primero conserva su `UsuarioId` | ✅ |
| Dos estudiantes nuevos con el mismo `Usuario` nuevo (sin guardar) | 2601 | ✅ |
| `new Docente(usuario)` con rol Estudiante o Administrador | `InvalidOperationException` | ✅ (2) |
| `new Estudiante(…, usuario)` y `AsociarUsuario(usuario)` con rol Docente o Administrador | `InvalidOperationException`; el estudiante queda sin usuario | ✅ (2) |
| Sobrecargas con el rol correcto | Se aceptan | ✅ |
| `AsociarUsuario(otroId)` con un usuario ya asociado | `InvalidOperationException`; conserva el original | ✅ |
| Índices `UX_Docentes_UsuarioId` (único) y `UX_Estudiantes_UsuarioId` (único y filtrado) | Existen | ✅ |

**D-02 – Corregido (21 casos, `RestriccionesCheckTests.Regresion_D02_*` + `Usuario_RolValido_SeAcepta`):**

| Caso | Esperado | Resultado |
|---|---|---|
| Rol `docente`, `DOCENTE`, `Docente␠`, `Docente␠␠`, `␠Docente`, `administrador`, `Administrador␠`, `ESTUDIANTE` | 547 (`CK_Usuarios_Rol`) | ✅ (8) |
| TipoEvento `ingreso`, `INGRESO`, `Ingreso␠`, `salida` | 547 (`CK_EventosParticipante_TipoEvento`) | ✅ (4) |
| Otros enums: Matrícula `activa`, Sesión `Finalizada␠`, VínculoExterno `ESTUDIANTE` | 547 en su CHECK | ✅ (3) |
| Valores canónicos: Rol `Docente`, `Estudiante`, `Administrador`; TipoEvento `Ingreso`, `Salida` | Se aceptan | ✅ (5) |
| `sys.check_constraints` | Exactamente **9** CHECK de enums con `Latin1_General_100_BIN2` y `datalength(rtrim(...))`, todos con `is_disabled = 0` e `is_not_trusted = 0`: AjustesAsistencia (EstadoAnterior, EstadoNuevo), Asistencias_Estado, EventosParticipante_TipoEvento, Matriculas_Estado, SesionesClase_Estado, Sincronizaciones_Resultado, Usuarios_Rol, VinculosExternos_TipoEntidad | ✅ |

### 3. Pruebas unitarias nuevas (`AulaCheck.UnitTests`, 104 casos)
| Clase | Casos | Contenido | Resultado |
|---|---|---|---|
| `AuthServiceTests` | 39 | Hechas con fakes y un `TimeProvider` falso (`RelojFalso`). **Email:** normalizado antes de consultar (mayúsculas, espacios, tabuladores); `EnmascararEmail` (`do***@…`, local de 1–2 letras, sin `@`, nulo). **Inexistente:** 401, una sola verificación, con la contraseña recibida y contra un hash que no es de ningún usuario (y se reutiliza); no guarda nada ni emite tokens. **Inactivo:** 401 con la contraseña correcta o incorrecta, verifica el hash (mismo costo) y no toca el contador ni `UltimoAccesoUtc`. **Bloqueo:** contador 1–4; la 5.ª responde 401, bloquea 15 min y reinicia el contador; la 6.ª responde 429 con 900 s; a los 10,4 s quedan 890 s (`ceil`); en el último milisegundo, 1 s; la contraseña correcta durante el bloqueo → 429 y no emite token; los intentos durante el bloqueo no lo extienden; el bloqueo es por cuenta; respeta `Auth:Lockout`. **Vencimiento:** exactamente en `BloqueadoHastaUtc` se puede entrar; un fallo tras el vencimiento empieza un conteo nuevo. **Éxito:** reinicia el contador, limpia el bloqueo, actualiza `UltimoAccesoUtc` (hora del reloj falso) y guarda. **Token:** `docente_id` y `estudiante_id` según el rol y la ficha. **Logs:** sin contraseñas, hashes, tokens ni correos completos. **`/me`:** perfiles según el rol, `Kind = Utc`, `null` para id ≤ 0, inexistente o inactivo | ✅ 39/39 |
| `UsuarioBloqueoTests` | 20 | Bloqueo justo al llegar al máximo (1, 2, 5); límite `EstaBloqueado` (0 ms, −1 ms, exacto, +1 ms); limpieza del bloqueo vencido; segundo bloqueo; `RegistrarAccesoExitoso`; configuración no positiva lanza sin cambiar el estado; 3 roles; rol no definido | ✅ 20/20 |
| `JwtTokenServiceTests` | 15 | Claims exactos `{sub, email, name, role, jti, iat, nbf, exp, iss, aud}` + `docente_id`/`estudiante_id` solo cuando corresponde; `jti` único (50 tokens); `iat` = `nbf` truncados a segundos; `exp = iat + 3600` y respeta `ExpirationMinutes`; `ExpiresAtUtc` (`Utc`) = `exp`; cabecera `alg: HS256`, `typ: JWT`; firma válida con la clave, `iss` y `aud` (inválida con otra clave); clave UTF-8 no Base64; clave nula, vacía o corta → lanza sin revelar la clave | ✅ 15/15 |
| `OptionsValidatorsTests` | 27 | Clave nula, vacía, en blanco, Base64 de 16/31 bytes, 31 bytes UTF-8 y una cadena de 40 caracteres que decodifica a 30 bytes → error que menciona `Jwt:SigningKey` y **no contiene la clave**. Además: la canalización real de opciones lanza `OptionsValidationException` sin la clave. Claves de 32/64 bytes válidas. Límites de Issuer, Audience, ExpirationMinutes (1–1440) y ClockSkewSeconds (0–300). Valores por defecto = contrato (5 intentos, 15 min, 10/60 s, 60 min, 30 s). `AuthOptionsValidator` con valores no positivos | ✅ 27/27 |
| `TokenEmitidoToStringTests` | 3 | Regresión de D-03: `TokenEmitido.ToString()` muestra `AccessToken = ***` y conserva la expiración; `SesionIniciada` no expone el token anidado; la igualdad de valor no cambia | ✅ 3/3 |

### 4. Integración de la API con datos FALSOS (`AulaCheck.IntegrationTests/Auth`, 140 casos, y `Contratos`, 6 casos)
Repositorios y consultas en memoria (`DatosFalsos`). Los hashes son reales (`PasswordHasherService`), para que la revisión de los logs sea auténtica.

| Clase | Casos | Contenido | Resultado |
|---|---|---|---|
| `LoginTests` | 33 | **200:** forma exacta de `LoginResponse` (`accessToken`, `tokenType = "Bearer"`, `expiresAtUtc` con `Z` ≈ ahora + 3600 s, `expiresInSeconds = 3600`, `user {id, email, nombreCompleto, rol}`); el token valida con la clave de prueba, es HS256, `exp` = `expiresAtUtc` y lleva `docente_id`; el email se normaliza. **400** (`ValidationProblemDetails`, claves de `errors` = propiedades): `{}`, vacíos, nulos, falta uno, email inválido, contraseña de 129 caracteres, email de 258 caracteres, JSON mal formado; una contraseña de exactamente 128 caracteres no da 400. **401** idéntico (salvo `traceId`) para correo inexistente, contraseña incorrecta e inactivo. **429** en la 6.ª con `Retry-After` entero de 890–900 s, también con la contraseña correcta. Un login exitoso tras 4 fallos reinicia el contador. Un token basura no impide el login. Sin cuerpo → 415. **Regresión D-04** (13 casos): 405/415 para anónimos y con token, 401 en acciones protegidas, 404 en rutas inexistentes y nunca 2xx con métodos no soportados | ✅ 33/33 |
| `PermisosTests` | 48 | **Matriz completa** (24 casos, abajo). 401 con `Accept: text/html` sigue siendo ProblemDetails. **`/me`:** docente con ficha (`departamento: null`), estudiante con ficha, administrador, docente y estudiante sin ficha (ambos `null`); usuario inactivo o inexistente con token válido → 401; `sub` no numérico, 0 o negativo → 401. **`/api/usuarios`:** sin `passwordHash` ni el hash real; forma exacta. **Listados:** forma exacta; `[]` sin ficha. Un token creado con la clave de prueba se acepta. Roles con otra grafía (`administrador`, `ADMINISTRADOR`, `Administrador␠`, `Admin`) → 403 | ✅ 48/48 |
| `TokensInvalidosTests` | 30 | Ver la lista de tokens inválidos | ✅ 30/30 |
| `RateLimitTests` | 1 | `PermitLimit = 3` configurado en la prueba: la 4.ª petición → 429 ProblemDetails con `Retry-After` entero (1–60). Las peticiones inválidas también cuentan. `/health` y `/me` no se ven afectados. En las demás factories el límite es 100 000 | ✅ 1/1 |
| `OpenApiYRutasTests` | 21 | `/health`, `/openapi/v1.json`, `/swagger` y `/swagger/index.html` son anónimos (200). `components.securitySchemes.Bearer` = `http`/`bearer`/`JWT`, sin requisito global. `/me`, `/usuarios`, `/docentes/me/asignaturas` y `/estudiantes/me/matriculas` exigen Bearer; login y health no. El login documenta 200/400/401/429. Rutas inexistentes → 404 con y sin token (`/ruta-que-no-existe`, `/api/no-existe`, `/api/usuarios/123`, `/api/auth/me/extra`). En Production: documentación 404 y seguridad funcionando (401/403) | ✅ 21/21 |
| `ArranqueSinClaveTests` | 4 | Production y Development con clave vacía o de 31/14 bytes: la API **no arranca** y la excepción menciona `Jwt:SigningKey` sin contener la clave | ✅ 4/4 |
| `LogsSegurosTests` | 3 | Ver "Logs seguros" (incluye la regresión de D-03) | ✅ 3/3 |
| `Contratos/ContratosToStringTests` | 6 | Regresión de D-03: `ToString()` de `LoginRequest` (correo enmascarado, `Password = ***`) y de `LoginResponse` (`AccessToken = ***`); la igualdad de valor no cambia | ✅ 6/6 |

### 5. Logs seguros
Se capturan los logs con un `ILoggerProvider` de prueba (`CapturaDeLogs`): mensaje, valores estructurados y excepción.

Escenario: login exitoso, contraseña incorrecta, correo inexistente, `/me` con un token válido, con un token manipulado y con otro rol (403).

- **Con la configuración entregada** (`Default: Information`, `Microsoft.AspNetCore: Warning`): ningún log contiene las contraseñas usadas, el `accessToken` (completo, payload o firma), la firma del token manipulado, el `PasswordHash`, `Bearer ey…` ni los correos completos de los intentos fallidos. Los correos aparecen enmascarados (`qa***@qa.aulacheck.test`, `zz***@qa.aulacheck.test`). El login exitoso se registra solo con `UsuarioId`. ✅
- **Con todos los niveles (Trace), tras la corrección de D-03:** ningún mensaje contiene contraseñas, tokens, hashes, la cabecera Authorization ni correos completos, tampoco el evento 102 de MVC, que ahora muestra `LoginRequest { Email = do***@…, Password = *** }`. Antes de la corrección, ese evento era la única fuga (D-03).
- En E2E (contra la base real), los logs tampoco contienen la contraseña demo, la del usuario temporal, las incorrectas ni el correo completo. ✅

### 6. End to end contra `AulaCheckDB` (`E2E/AulaCheckDbE2ETests`, 17 casos)
| Caso | Resultado |
|---|---|
| Login 200 con `admin@`, `docente01@` y `estudiante01@demo.aulacheck.test`. Rol y nombre `[DEMO] …` correctos. En la base: `UltimoAccesoUtc` actualizado, contador 0 y sin bloqueo | ✅ (3) |
| `/me` docente01 → ficha `DEMO-D01` (Id y departamento iguales a la base), `estudiante: null`, `docente_id` en el token = Id de la ficha | ✅ |
| `/me` estudiante01 → ficha `DEMO-0001` (Id y email institucional iguales a la base), `docente: null`, `estudiante_id` en el token | ✅ |
| `/me` admin → `docente` y `estudiante` `null`; el token no lleva `docente_id` ni `estudiante_id` | ✅ |
| `/api/docentes/me/asignaturas` (docente01) = consulta SQL (Id, código, nombre, sección, periodo y matrículas **Activa**, en el mismo orden) | ✅ |
| `/api/estudiantes/me/matriculas` (estudiante01) = consulta SQL (incluye el estado) | ✅ |
| `/api/usuarios` (admin) = 11 usuarios iguales a la base (Id, email, rol, activo); 1/2/8 por rol; **sin `passwordHash`** ni ningún hash real en el JSON | ✅ |
| Otro rol con datos reales → 403 (docente→usuarios, estudiante→asignaturas, admin→matrículas) | ✅ (3) |
| Usuario temporal [QA]: 4 contraseñas incorrectas → contador 1–4 en la base. La 5.ª → 401 y en la base `BloqueadoHastaUtc` ≈ ahora + 15 min y contador 0. La 6.ª → 429 con `Retry-After` 840–900. La contraseña correcta → 429. Logs limpios. **Borrado en `finally`** y comprobado | ✅ |
| Usuario temporal [QA] inactivo con la contraseña correcta → 401 "Credenciales inválidas."; no actualiza `UltimoAccesoUtc` ni el contador | ✅ |
| Usuario temporal desactivado con un token vigente → `/me` 401. `/api/estudiantes/me/matriculas` sigue respondiendo 200 `[]` (comportamiento aceptado en "Precisiones") | ✅ |
| Contraseñas protegidas: 11 hashes, ninguno igual a la contraseña demo ni la contiene, todos con formato V3 (0x01) y distintos | ✅ |
| No quedan usuarios `[QA]` ni `@qa.aulacheck.test` | ✅ |

## Matriz de permisos verificada (`PermisosTests.MatrizDePermisos`, 24 casos)
Los tokens se obtuvieron con login real contra la API de pruebas. Cada 401 se verificó con `WWW-Authenticate: Bearer` (sin parámetros) y ProblemDetails, y cada 403 con ProblemDetails y sin `WWW-Authenticate`.

| Recurso | Anónimo | Estudiante | Docente | Administrador |
|---|---|---|---|---|
| `GET /health` | 200 ✅ | 200 ✅ | 200 ✅ | 200 ✅ |
| `POST /api/auth/login` | 200 ✅ | 200 ✅ | 200 ✅ | 200 ✅ |
| `GET /api/auth/me` | 401 ✅ | 200 ✅ | 200 ✅ | 200 ✅ |
| `GET /api/usuarios` | 401 ✅ | 403 ✅ | 403 ✅ | 200 ✅ |
| `GET /api/docentes/me/asignaturas` | 401 ✅ | 403 ✅ | 200 ✅ | 403 ✅ |
| `GET /api/estudiantes/me/matriculas` | 401 ✅ | 200 ✅ | 403 ✅ | 403 ✅ |

Los textos de `detail` coinciden con "Precisiones":
- 401 de sesión: "Se requiere un token de acceso válido."
- 401 de login: "Credenciales inválidas."
- 403: "No tiene permisos para acceder a este recurso."
- 429: "Demasiados intentos. Intente más tarde."

## Tokens inválidos probados (todos → 401 con `WWW-Authenticate: Bearer` y ProblemDetails, contra `/api/usuarios` con rol Administrador)
1. **Expirado** más allá del ClockSkew: `exp` hace 31 s, 60 s y 1 h (3 casos). Control: `exp` hace 10 s (dentro de los 30 s) → 200.
2. `nbf` 5 minutos en el futuro.
3. Sin `exp`.
4. **Firma manipulada** (un carácter en medio de la firma).
5. Firma eliminada, conservando `alg: HS256`.
6. **Payload manipulado:** `role` Estudiante → Administrador sin volver a firmar.
7. Payload manipulado: `sub` cambiado (en `/me`).
8. **`alg: none`** sin firma (en `/api/usuarios` y en `/me`).
9. **Firmado con otra clave** (64 bytes aleatorios).
10. **Otro issuer** (`Otro.Emisor`).
11. **Otra audiencia** (`Otra.Audiencia`).
12. **Otro algoritmo** con la misma clave: **HS512** y HS384.
13. **Mal formados:** `no-es-un-jwt`, `abc.def`, `a.b.c`, `eyJhbGciOiJIUzI1NiJ9.e30`, `...`.
14. `Authorization: Bearer ` sin token.
15. **Esquema distinto de Bearer:** `Basic …`, `Token <jwt>`, `JWT <jwt>`, el token sin esquema y `Bearer<jwt>` sin espacio.
16. Token en la query string (`?access_token=`), que no se acepta.
17. Control: un token basura en `/health` (anónimo) no afecta (200).

## Defectos nuevos (ambos corregidos por backend-dev y verificados con pruebas de regresión)

| Defecto | Severidad | Estado | Regresión |
|---|---|---|---|
| D-03 – Con logs Trace de MVC, la contraseña del login se registraba en claro | Media (latente) | ✅ **Corregido y verificado** | 2 pruebas de API en Trace + 6 de `ToString()` (API) + 3 de `ToString()` (`TokenEmitido`) |
| D-04 – Un cliente anónimo recibía 401 en lugar de 405/415 en el login | Baja | ✅ **Corregido y verificado** | 13 casos en `LoginTests.Regresion_D04_*` |

### D-03 (severidad media, latente) – Con logs Trace de MVC, la contraseña del login se registraba en claro
- **Pasos:**
  1. Configurar `Logging:LogLevel:Microsoft.AspNetCore` (o `Default`) en `Trace`.
  2. Hacer `POST /api/auth/login` con cualquier credencial.
- **Esperado:** ningún log contiene la contraseña ni el correo completo (contrato, "Secretos/Logs": "nunca se registran contraseñas").
- **Obtenido (antes de la corrección):** la categoría `Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvoker`, evento 102 (Trace), registraba:
  `Executing action method AulaCheck.Api.Controllers.AuthController.Login (AulaCheck.Api) with arguments (LoginRequest { Email = docente@qa.aulacheck.test, Password = Qa.Fake-Clave-2026! }, …)`
  - Ocurría tanto en el login exitoso como en el fallido.
  - Era la única fuga en Trace.
  - Con la configuración entregada (`Microsoft.AspNetCore: Warning`) no se emitía.
- **Causa:** el `ToString()`/`PrintMembers` que genera el compilador para el `record LoginRequest` (`backend/src/AulaCheck.Api/Contracts/AuthContracts.cs`).
- **Corrección (backend-dev):**
  - `LoginRequest`, `LoginResponse` y `TokenEmitido` sobrescriben `PrintMembers`.
  - `LoginRequest` imprime `Email = <do***@dominio>, Password = ***`.
  - Los tokens se muestran como `AccessToken = ***`.
- **Regresión:**
  - `LogsSegurosTests.Regresion_D03_EnTrace_NingunLogContieneSecretosNiCorreosCompletos`:
    - Todos los niveles en Trace, incluido `Microsoft.AspNetCore`.
    - Escenario: login exitoso, contraseña incorrecta, correo inexistente, `/me` con un token válido, con uno manipulado y con otro rol.
    - Ningún mensaje contiene las contraseñas, el `accessToken` (completo, payload o firma), el `PasswordHash`, `Bearer ey…` ni los correos completos (ni siquiera el del login exitoso). Esto incluye el evento 102.
  - `LogsSegurosTests.Regresion_D03_EnTrace_Evento102MuestraLoginRequestEnmascarado`:
    - Comprueba que el evento 102 se sigue emitiendo, así que la prueba anterior es significativa.
    - Muestra `Password = ***` y los correos enmascarados (`do***@…`, `qa***@…`).
  - `Contratos/ContratosToStringTests` (AulaCheck.IntegrationTests; son unitarias y no hospedan la API, pero viven en ese proyecto porque UnitTests no referencia AulaCheck.Api):
    - `LoginRequest.ToString()` enmascara el correo (también con mayúsculas y espacios) y oculta la contraseña. No falla con nulos.
    - `LoginResponse.ToString()` oculta el `accessToken`.
    - La igualdad de valor no cambia.
  - `UnitTests/Seguridad/TokenEmitidoToStringTests`:
    - `TokenEmitido.ToString()` oculta el token y conserva `ExpiresAtUtc` y `ExpiresInSeconds`.
    - `SesionIniciada` (que anida `TokenEmitido`) tampoco lo expone.
    - La igualdad de valor no cambia.

### D-04 (severidad baja) – Un cliente anónimo recibía 401 en lugar de 405/415 en el login
- **Pasos:**
  1. Sin token, `GET /api/auth/login`, o
  2. Sin token, `POST /api/auth/login` con `Content-Type: application/x-www-form-urlencoded` (o `text/plain`).
- **Esperado:** 405 Method Not Allowed / 415 Unsupported Media Type.
- **Obtenido (antes de la corrección):** 401 "Se requiere un token de acceso válido.". Con un token, en cambio, se obtenía 405/415.
- **Causa:** `SetFallbackPolicy` en `backend/src/AulaCheck.Api/Security/SecurityServiceCollectionExtensions.cs` exigía autenticación a los endpoints de rechazo 405/415 que genera el enrutamiento.
- **Corrección (backend-dev):** la política de reserva solo exige autenticación en acciones de controlador.
- **Regresión (`LoginTests`):**
  - `Regresion_D04_LoginConMetodoOContentTypeIncorrecto_405Y415` (anónimo y con token):
    - `GET` → 405.
    - `POST` form-urlencoded → 415.
    - `POST` `text/plain` → 415.
    - Sin `WWW-Authenticate`.
  - `Regresion_D04_AnonimoEnAccionesProtegidasYRutasInexistentes`:
    - Sin token, `/api/auth/me`, `/api/usuarios`, `/api/docentes/me/asignaturas` y `/api/estudiantes/me/matriculas` siguen dando **401** con `WWW-Authenticate: Bearer` y ProblemDetails.
    - `/api/no-existe` (GET y POST), `/api/usuarios/123` y `/ruta-que-no-existe` siguen dando **404**.
  - `Regresion_D04_MetodoNoSoportadoEnRutaProtegida_NoEs2xx`: `POST /api/usuarios`, `DELETE /api/auth/me` y `PUT /api/docentes/me/asignaturas` sin token nunca dan 2xx (405 o 401).
  - Siguen pasando: la matriz de permisos completa (24 casos), los 30 casos de tokens inválidos y las pruebas de OpenAPI y de rutas.

## Evidencia de integridad de `AulaCheckDB`
Se usó `database\verificacion\huella-datos.sql` (solo lectura; excluye `UltimoAccesoUtc` y las columnas de bloqueo) antes de crear las pruebas y después de la ejecución final:
- **Resultado: huella idéntica** (`diff` sin diferencias en las 13 filas).

| Tabla | Filas antes | Filas después | Huella antes = después |
|---|---|---|---|
| academico.AjustesAsistencia | 0 | 0 | NULL = NULL |
| academico.Asignaturas | 3 | 3 | -1922688881 |
| academico.Asistencias | 0 | 0 | NULL = NULL |
| academico.Docentes | 2 | 2 | 13104 |
| academico.Estudiantes | 10 | 10 | 1924037046 |
| academico.Matriculas | 22 | 22 | 1515776 |
| academico.Participaciones | 12 | 12 | 1518720413 |
| academico.SesionesClase | 2 | 2 | -122346049 |
| integracion.EventosParticipante | 26 | 26 | -1630729439 |
| integracion.ReunionesVirtuales | 1 | 1 | -1242284715 |
| integracion.Sincronizaciones | 0 | 0 | NULL = NULL |
| integracion.VinculosExternos | 13 | 13 | 1882919489 |
| seguridad.Usuarios (sin `admin%`, criterio del script) | 10 | 10 | -1058434660 |

Comprobaciones adicionales (solo lectura):
- `seguridad.Usuarios`: **11 filas** antes y después. La huella completa con el administrador (`Id, Email, PasswordHash, NombreCompleto, Rol, Activo, CreadoEnUtc`) es `-1296976350` antes y después.
- **0** usuarios `[QA]` o `@qa.aulacheck.test`.
- `SUM(IntentosFallidosConsecutivos) = 0` y ningún `BloqueadoHastaUtc` en los usuarios demo.
- `UltimoAccesoUtc`: solo cambió en `docente01`, `estudiante01` y `admin`, por logins exitosos (efecto permitido).
- Migraciones: las mismas 2. Bases `AulaCheck%`: solo `AulaCheckDB` (recuperación `FULL`, sin cambios).

## Observaciones
1. **Enumeración por bloqueo (por diseño del contrato).** Un correo inexistente responde siempre 401, mientras que una cuenta existente responde 429 tras 5 fallos. Un atacante puede distinguir cuentas existentes (y bloquearlas 15 minutos). El contrato exige el 429, así que no se reporta como defecto. El límite por IP lo mitiga en parte. Si se quiere eliminar la señal, se podría simular un contador para los correos inexistentes.
2. **401 de login sin `WWW-Authenticate`.** El contrato solo lo exige en el 401 de sesión, pero RFC 9110 pide la cabecera en todo 401. Queda documentado en `LoginTests` (aserción explícita).
3. **Rate limiting tras un proxy.** La partición usa `RemoteIpAddress`. Si en el futuro hay un proxy inverso sin `ForwardedHeaders`, todos los clientes compartirían el límite. En TestServer la IP es nula (partición "desconocido").
4. **Token vigente tras desactivar un usuario.** Verificado en E2E: `/me` → 401, pero los endpoints de listado siguen respondiendo 200 hasta el `exp`. Coincide con "Precisiones"; debe revisarse cuando existan escrituras.
5. **Roles sensibles a mayúsculas:** `administrador`, `ADMINISTRADOR`, `Administrador␠` y `Admin` en el token → 403. El esquema `bearer` en minúsculas sí se acepta (conforme a RFC 6750).
6. **Claves Base64 "accidentales".** Una cadena de 32 caracteres o más que también es Base64 válido se decodifica y puede quedar por debajo de 32 bytes (p. ej. 40 caracteres → 30 bytes). Se rechaza al arrancar (comportamiento documentado en `JwtOptions`). `scripts/new-jwt-key.ps1` genera Base64, así que no afecta al flujo normal.
7. **Hash ficticio estático.** `AuthService._hashFicticio` es `static` y se calcula con el primer `IPasswordHasher` que lo necesita. En producción hay un solo hasher (singleton), pero en pruebas con hashers distintos el valor se comparte entre instancias. Las pruebas no dependen de su formato.
8. **IDENTITY avanzado.** `IDENT_CURRENT('seguridad.Usuarios')` pasó de 73 a 217. Se debe a los rollbacks de `DatabaseTests` y a los usuarios temporales E2E confirmados y borrados. Los datos no cambiaron. No se ejecutó `DBCC CHECKIDENT` (no autorizado).
9. **Requisitos de ejecución.** `DatabaseTests` y las E2E requieren `AulaCheckDB` con los datos demo de la Fase 3. Se ejecutan serializados entre sí por el bloqueo de archivo; el resto de la solución sigue en paralelo. La ejecución completa tarda unos 10 s.
10. Tras la corrección de D-04, un método no soportado en una ruta protegida se resuelve con 405 o 401 según el caso (nunca 2xx). La regresión acepta ambos: no forma parte del contrato.
