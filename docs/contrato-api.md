# Contrato de la API – AulaCheck

Propiedad del arquitecto. Backend y Flutter **no** cambian este archivo por su cuenta.

- **URL base (desarrollo):** `http://localhost:5250`. Desde el emulador Android: `http://10.0.2.2:5250`.
- **HTTPS (puerto 7250):** reservado, pero **no habilitado** en desarrollo. Habilitarlo requeriría crear o confiar un certificado de desarrollo en el almacén global del usuario (ver la política de aislamiento). **En producción, JWT exige HTTPS.**
- **Formato:** JSON (UTF-8), propiedades en camelCase, fechas en ISO-8601 UTC con sufijo `Z`.
- **Errores:** `application/problem+json` (RFC 9457 – ProblemDetails), incluidos 400, 401, 403, 404, 429 y 500. Los mensajes **nunca** revelan si un correo existe, ni contraseñas, tokens o trazas internas.
- **Documentación:**
  - OpenAPI: `GET /openapi/v1.json`
  - Swagger UI: `GET /swagger` (solo en Development). Incluye el botón **Authorize** (esquema `Bearer`).

## Fase 1

### `GET /health`
Estado del servicio. Es anónimo y no depende de la base de datos.

**200 OK** si todo está sano. **503 Service Unavailable** si algún chequeo falla. Cuerpo en ambos casos:
```json
{
  "status": "Healthy",
  "service": "AulaCheck.Api",
  "version": "0.1.0",
  "environment": "Development",
  "timestampUtc": "2026-11-10T23:59:00Z",
  "integrations": {
    "canvas": { "mode": "Simulated", "description": "Simulador de Canvas (no hay integración real)" },
    "zoom":   { "mode": "Simulated", "description": "Simulador de Zoom (no hay integración real)" }
  },
  "checks": [ { "name": "self", "status": "Healthy", "description": "La API responde" } ]
}
```
- `status`: `Healthy` | `Degraded` | `Unhealthy`. **Solo `Healthy` responde 200.** `Degraded` y `Unhealthy` responden 503 (criterio conservador, verificado por QA).
- `integrations.*.mode` vale siempre `Simulated` mientras no exista una integración real.

## Fase 3 – Autenticación (JWT) y roles

### Roles
`Administrador` | `Docente` | `Estudiante` (valores exactos y sensibles a mayúsculas).

### Token
- **Tipo:** JWT firmado con HMAC-SHA256 (`HS256`). La clave tiene al menos 256 bits y **nunca** se versiona (ver "Secretos").
- **Emisor (`iss`):** `AulaCheck.Api` · **Audiencia (`aud`):** `AulaCheck.Clients`
- **Expiración:** 60 minutos (configurable en `Jwt:ExpirationMinutes`). Tolerancia de reloj (`ClockSkew`): 30 segundos.
- **Claims:**
  - `sub`: Id del usuario
  - `email`
  - `name`: nombre completo
  - `role`: rol
  - `jti`: identificador único del token
  - `iat`: momento de emisión
  - Solo en algunos casos: `docente_id` (si el usuario es docente) o `estudiante_id` (si es estudiante y tiene ficha)
- **Validaciones:** firma, `iss`, `aud`, `exp` y `nbf`. Se rechazan tokens sin firma (`alg: none`), con otro algoritmo, con firma o contenido manipulado, expirados o con otra clave.
- **Envío:** cabecera `Authorization: Bearer <token>`.
- **Sin refresh token en esta fase:** cuando el token expira (401), el cliente debe volver a iniciar sesión.

### `POST /api/auth/login` (anónimo)
Petición:
```json
{ "email": "docente1@demo.aulacheck.test", "password": "••••••••" }
```
| Código | Cuándo | Cuerpo |
|---|---|---|
| **200** | Credenciales válidas, usuario activo y no bloqueado | `LoginResponse` |
| **400** | Falta el email o la contraseña, el email tiene formato inválido o algún campo supera su longitud (email 256, contraseña 128) | ProblemDetails de validación (`errors`) |
| **401** | El correo no existe, la contraseña es incorrecta o el usuario está inactivo. **Siempre el mismo mensaje**: "Credenciales inválidas." | ProblemDetails |
| **429** | Límite de intentos por cliente superado, o cuenta bloqueada temporalmente. Incluye la cabecera `Retry-After` en segundos | ProblemDetails: "Demasiados intentos. Intente más tarde." |

`LoginResponse`:
```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "tokenType": "Bearer",
  "expiresAtUtc": "2026-11-11T19:00:00Z",
  "expiresInSeconds": 3600,
  "user": { "id": 1, "email": "docente1@demo.aulacheck.test", "nombreCompleto": "[DEMO] ...", "rol": "Docente" }
}
```

**Protección contra intentos repetidos** (dos capas):
1. **Límite por cliente** (rate limiting de ASP.NET Core), particionado por IP: 10 intentos por minuto en `/api/auth/login`, configurable en `Auth:RateLimit:*`. Al superarlo responde 429.
2. **Bloqueo por cuenta**, persistido en `seguridad.Usuarios`: después de 5 contraseñas incorrectas **consecutivas**, la cuenta queda bloqueada 15 minutos (configurable en `Auth:Lockout:*`) y responde 429. Un inicio de sesión exitoso reinicia el contador.
- Un correo inexistente cuesta lo mismo que uno existente: se verifica contra un hash ficticio, para no revelar qué cuentas existen por el tiempo de respuesta.
- El inicio de sesión exitoso actualiza `UltimoAccesoUtc`.

### `GET /api/auth/me` (requiere autenticación, cualquier rol)
**200**:
```json
{
  "id": 1, "email": "...", "nombreCompleto": "[DEMO] ...", "rol": "Docente",
  "activo": true, "ultimoAccesoUtc": "2026-11-11T18:00:00Z",
  "docente": { "id": 1, "codigoEmpleado": "DEMO-D01", "departamento": "..." },
  "estudiante": null
}
```
- `docente` y `estudiante` son `null` cuando no aplican.
- **401** si no hay token, es inválido o expiró, o si el usuario ya no existe o está inactivo.

### Endpoints de verificación de permisos (solo lectura)
Las fases siguientes los ampliarán.

| Método y ruta | Roles | Respuesta 200 |
|---|---|---|
| `GET /api/usuarios` | Administrador | Lista de usuarios `{id, email, nombreCompleto, rol, activo, ultimoAccesoUtc}`, **nunca** con `passwordHash` |
| `GET /api/docentes/me/asignaturas` | Docente | Las asignaturas del docente autenticado `{id, codigo, nombre, seccion, periodo, estudiantesMatriculados}` |
| `GET /api/estudiantes/me/matriculas` | Estudiante | Las matrículas del estudiante autenticado `{asignaturaId, codigo, nombre, seccion, periodo, estado}` |

- Sin token: **401**. Con un token válido de otro rol: **403**.
- Las respuestas 401 y 403 son ProblemDetails e incluyen la cabecera `WWW-Authenticate: Bearer` en el caso de 401.

### Matriz de permisos
| Recurso | Anónimo | Estudiante | Docente | Administrador |
|---|---|---|---|---|
| `GET /health` | ✅ | ✅ | ✅ | ✅ |
| `POST /api/auth/login` | ✅ | ✅ | ✅ | ✅ |
| `GET /api/auth/me` | 401 | ✅ | ✅ | ✅ |
| `GET /api/usuarios` | 401 | 403 | 403 | ✅ |
| `GET /api/docentes/me/asignaturas` | 401 | 403 | ✅ | 403 |
| `GET /api/estudiantes/me/matriculas` | 401 | ✅ | 403 | 403 |

### Precisiones (revisadas después de la implementación)
- **ProblemDetails:** el mensaje para el usuario va en `detail`; `title` es la descripción estándar del código HTTP. Puede incluir `traceId`.
  - 401 de login: `detail = "Credenciales inválidas."`.
  - 401 de sesión: `detail = "Se requiere un token de acceso válido."`.
  - 403: `detail = "No tiene permisos para acceder a este recurso."`.
  - 429: `detail = "Demasiados intentos. Intente más tarde."`.
  - El cliente distingue el 401 de login del 401 de sesión por la ruta (`/api/auth/login`).
- **400:** formato `ValidationProblemDetails` de ASP.NET Core; las claves de `errors` son los nombres de las propiedades.
- **429:** `Retry-After` siempre viene en **segundos enteros**, tanto en el límite por cliente como en el bloqueo de cuenta.
- **Secuencia de bloqueo:** la 5.ª contraseña incorrecta responde 401 y bloquea la cuenta. Los intentos siguientes responden 429 hasta que vence el bloqueo.
- **`tokenType`:** siempre `"Bearer"`.
- **Cierre de sesión:** solo local (el cliente borra el token). No hay lista de revocación: un token emitido vale hasta su `exp`. Un endpoint de logout o revocación y el refresh token quedan para una fase futura.
- **Usuario desactivado con un token vigente:** `/api/auth/me` responde 401. Los demás endpoints confían en el token hasta su expiración (máximo 60 min). Esto se revisará cuando existan operaciones de escritura.
- **`/me`:**
  - `docente` = `{id, codigoEmpleado, departamento|null}`.
  - `estudiante` = `{id, numeroCuenta, emailInstitucional}`.
  - `ultimoAccesoUtc` puede ser `null`.
- **Listados:**
  - `estudiantesMatriculados` cuenta solo las matrículas `Activa`.
  - `GET /api/estudiantes/me/matriculas` incluye las matrículas `Activa` y `Retirada`.
  - Las asignaturas del docente incluyen las inactivas.
  - Si un Docente o Estudiante no tiene ficha académica, la lista es `[]` con 200.
- **Contraseña:** no se recorta. Longitud máxima de 128; la mínima se definirá cuando exista el registro o el cambio de contraseña.
- **`/health`** no usa ProblemDetails ni en 503: siempre devuelve su propio cuerpo.
- **Idioma:** los mensajes `detail` están en español. No se usa `Accept-Language`.
- **Versionado:** las rutas no llevan versión. Si se introduce un cambio incompatible, se agregará el prefijo `/api/v2` y se mantendrá `/api`.
- **Dispositivo físico / HTTPS:** fuera de alcance. Requiere autorización del usuario (firewall, interfaz de escucha o certificados).

## Fase 4 (parte A) – Validación de sesión, usuarios desactivados y revocación

Sustituye estas precisiones de la Fase 3: "Usuario desactivado con un token vigente" y "Cierre de sesión: solo local".

### Validación de cada petición autenticada
Además de firma, emisor, audiencia y vigencia, **cada** petición con token se valida contra la base (`seguridad.Usuarios` / `seguridad.TokensRevocados`). Responde **401** (mismo ProblemDetails "Se requiere un token de acceso válido." y `WWW-Authenticate: Bearer`) si:
1. el usuario (`sub`) no existe;
2. el usuario está **inactivo** (`Activo = 0`), lo que aplica en **todos** los endpoints protegidos, no solo en `/me`;
3. el claim `sst` (sello de seguridad) no coincide con el `SelloSeguridad` actual del usuario. El sello cambia al **cerrar todas las sesiones**, así que los tokens emitidos antes quedan invalidados;
4. el `jti` del token está en la lista de revocados. Esto ocurre al **cerrar la sesión actual**.

Los tokens emitidos antes de esta fase no tienen `sst`, así que se rechazan con 401 y el cliente debe volver a iniciar sesión.

Nuevo claim en el token: `sst`, el sello de seguridad del usuario (GUID en formato texto). No es secreto, pero no es predecible.

### `POST /api/auth/logout` (autenticado, cualquier rol)
Revoca **solo el token actual**: guarda su `jti` hasta su `exp`.
- **204** sin cuerpo. Es idempotente: si el token ya está revocado, el siguiente uso responde 401.
- **401** si el token es inválido o ya fue revocado.

### `POST /api/auth/logout-all` (autenticado, cualquier rol)
Cierra **todas** las sesiones del usuario: rota su `SelloSeguridad`, así que todos sus tokens dejan de servir, incluido el actual.
- **204** sin cuerpo.
- **401** si el token es inválido.

### Compatibilidad con Flutter
- **Cerrar sesión:** llamar a `POST /api/auth/logout` y, con cualquier resultado (204, 401 o error de red), borrar el token local.
- **"Cerrar sesión en todos los dispositivos":** llamar a `POST /api/auth/logout-all`.
  - Con 204 o 401: cerrar la sesión local.
  - Con 5xx o error de red: conservar la sesión y ofrecer reintentar (las otras sesiones podrían seguir activas).
- **401 en cualquier endpoint, excepto `POST /api/auth/login`:** la sesión ya no es válida (expiró, fue revocada o el usuario está desactivado). Borrar el token e ir al login. En el login, 401 significa "Credenciales inválidas.".
- **Base de datos no disponible durante la validación de sesión:** responde **500** (ProblemDetails), **nunca 401**. El cliente no debe cerrar la sesión ante un 5xx.
- **Un logout repetido con el mismo token** responde 401, porque ese token ya está revocado. Un logout simultáneo con el mismo token nunca produce 500.
- **`WWW-Authenticate`:** siempre es `Bearer`, sin `error` ni `error_description` (`IncludeErrorDetails=false`). La API no revela el motivo del rechazo.
- **429:** en esta fase solo lo devuelve `POST /api/auth/login`.
- **Login durante un logout-all:** según el orden de las operaciones, el token nuevo puede emitirse con el sello anterior (y quedar invalidado) o con el nuevo. En el primer caso, el cliente recibirá 401 y volverá a iniciar sesión.

### Datos
- `seguridad.Usuarios.SelloSeguridad`: `uniqueidentifier NOT NULL DEFAULT NEWID()`. Las filas existentes reciben un valor nuevo.
- `seguridad.TokensRevocados`:
  - `Id` bigint PK
  - `Jti` nvarchar(64) **UNIQUE**
  - `UsuarioId` FK→Usuarios (NO ACTION). Índice compuesto (`UsuarioId`, `ExpiraEnUtc`): sirve a la FK y a la limpieza por usuario.
  - `ExpiraEnUtc` datetime2, con índice propio
  - `RevocadoEnUtc` datetime2, default `SYSUTCDATETIME()`
- Al revocar un token se eliminan los registros vencidos **del mismo usuario** (`ExpiraEnUtc < ahora − ClockSkew`, para no reactivar un token que todavía está dentro de la tolerancia de reloj), así la tabla no crece sin límite.
- Una petición autenticada a una ruta inexistente responde 404 sin consultar la base.

## Fase 4 (parte B) – Gestión académica: asignaturas, estudiantes y matrículas

**Reglas generales**
- Las escrituras las hace solo el **Administrador**. Un Docente solo **lee** sus propias asignaturas y las matrículas de ellas. El Estudiante conserva sus endpoints de la Fase 3.
- **Errores:**
  - 400: validación (`ValidationProblemDetails`).
  - 404: el recurso no existe. También se usa cuando un Docente intenta leer una asignatura **ajena**, para no revelar que existe.
  - 409: conflicto por duplicado o por dependencias. ProblemDetails con un `detail` en español que explica el motivo.
  - 422: regla de negocio. Por ejemplo, matricular en una asignatura inactiva o a un estudiante inactivo.
- **Borrado:**
  - `DELETE` físico solo si no hay dependencias; si las hay, responde **409** y sugiere desactivar.
  - Las matrículas no se borran: se retiran (`Estado = Retirada`), para conservar el historial.
- **Listados paginados:** `?pagina=1&tamano=20` (tamaño de 1 a 100, por defecto 20) y `?buscar=` (texto en código, nombre, número de cuenta o correo, según el recurso). Respuesta `{ "items": [...], "total": n, "pagina": 1, "tamano": 20 }`.
- **Textos:** se recortan los espacios, y los correos se guardan en minúsculas.
- **Respuestas 201:** incluyen la cabecera `Location`.

### Docentes (solo lectura, necesario para asignar asignaturas)
| Método y ruta | Roles | Respuestas |
|---|---|---|
| `GET /api/docentes` | Administrador | 200 `[{ id, usuarioId, codigoEmpleado, nombreCompleto, email, departamento }]` |

### Asignaturas
`AsignaturaDto = { id, codigo, nombre, seccion, periodo, activa, docente: { id, nombreCompleto, codigoEmpleado }, estudiantesMatriculados }` (este último cuenta solo las matrículas Activas).

| Método y ruta | Roles | Respuestas |
|---|---|---|
| `GET /api/asignaturas` | Administrador (todas) · Docente (solo las suyas) | 200 paginado. Filtros `?buscar=`, `?periodo=`, `?activa=` |
| `GET /api/asignaturas/{id}` | Administrador · Docente (si es suya) | 200 · 404 |
| `POST /api/asignaturas` | Administrador | 201 · 400 · 409 (`codigo+seccion+periodo` duplicado) · 422 (el docente no existe) |
| `PUT /api/asignaturas/{id}` | Administrador | 200 · 400 · 404 · 409 · 422 |
| `PATCH /api/asignaturas/{id}/estado` | Administrador | 200 · 404 |
| `DELETE /api/asignaturas/{id}` | Administrador | 204 · 404 · 409 (tiene matrículas o sesiones) |

- Cuerpo de `POST` y `PUT`: `{ codigo (≤20), nombre (≤150), seccion (≤10), periodo (≤20), docenteId }`.
- Cuerpo de `PATCH .../estado`: `{ activa: bool }`.

### Estudiantes (fichas académicas)
`EstudianteDto = { id, numeroCuenta, nombreCompleto, emailInstitucional, activo, usuarioId|null }`

| Método y ruta | Roles | Respuestas |
|---|---|---|
| `GET /api/estudiantes` | Administrador | 200 paginado. Filtros `?buscar=`, `?activo=` |
| `GET /api/estudiantes/{id}` | Administrador | 200 · 404 |
| `POST /api/estudiantes` | Administrador | 201 · 400 · 409 (`numeroCuenta` o `emailInstitucional` duplicado) |
| `PUT /api/estudiantes/{id}` | Administrador | 200 · 400 · 404 · 409 |
| `PATCH /api/estudiantes/{id}/estado` | Administrador | 200 · 404 |
| `DELETE /api/estudiantes/{id}` | Administrador | 204 · 404 · 409 (tiene matrículas, participaciones o asistencias) |

- Cuerpo de `POST` y `PUT`: `{ numeroCuenta (≤20), nombreCompleto (≤150), emailInstitucional (≤256, email) }`.
- Cuerpo de `PATCH .../estado`: `{ activo: bool }`.
- **Desactivar** un estudiante con usuario vinculado **también desactiva ese usuario**, y sus tokens dejan de servir de inmediato (parte A). Reactivarlo reactiva también el usuario.
- Esta fase **no** crea cuentas de usuario ni contraseñas para los estudiantes (fuera de alcance).

### Matrículas
`MatriculaDto = { asignaturaId, estudianteId, numeroCuenta, nombreCompleto, emailInstitucional, estado, fechaMatriculaUtc }`

| Método y ruta | Roles | Respuestas |
|---|---|---|
| `GET /api/asignaturas/{id}/matriculas` | Administrador · Docente (si es suya) | 200 `[MatriculaDto]`. Filtro `?estado=Activa\|Retirada` · 404 |
| `POST /api/asignaturas/{id}/matriculas` | Administrador | **201** si es nueva · **200** si estaba Retirada y se reactiva · 400 · 404 (asignatura o estudiante inexistente) · **409** si ya está Activa · **422** si la asignatura o el estudiante están inactivos |
| `PATCH /api/asignaturas/{id}/matriculas/{estudianteId}` | Administrador | 200 · 400 · 404 · 422 |

- Cuerpo de `POST`: `{ estudianteId }`.
- Cuerpo de `PATCH`: `{ estado: "Activa" | "Retirada" }`.

### Precisiones de la parte B (revisadas después de la implementación)
- **Location del 201 de matrícula:** `/api/asignaturas/{id}/matriculas`, que es el listado. No existe un GET individual de matrícula.
- **Dependencias que bloquean un `DELETE` (409)**, con un `detail` que las enumera y sugiere desactivar:
  - Asignatura: matrículas, sesiones o vínculos externos.
  - Estudiante: matrículas, participaciones, asistencias, eventos de reuniones, vínculos externos o **usuario vinculado**.
- **Orden de comprobación:**
  - POST de asignatura: 400 → 422 (el docente no existe) → 409.
  - POST de matrícula: 400 → 404 → 422 (asignatura o estudiante inactivos) → 409 o reactivación. Una matrícula Activa en una asignatura inactiva responde 422.
  - PATCH de matrícula: retirar siempre está permitido. Reactivar exige que la asignatura y el estudiante estén activos (422). Repetir el estado actual responde 200, sin cambios.
- **Valores exactos:** `estado` (en la consulta y en el cuerpo) acepta solo `Activa` o `Retirada`, distinguiendo mayúsculas; otro valor → 400. `activa`/`activo` en los PATCH de estado son obligatorios: un cuerpo vacío → 400.
- **Validación:**
  - Las longitudes se miden antes del recorte de espacios.
  - `buscar` admite hasta 100 caracteres. La búsqueda es por subcadena, sin distinguir mayúsculas, y los comodines `%`, `_` y `[` se tratan como literales.
  - Una página posterior a la última devuelve `items: []` con el `total` real.
- **Orden de los listados:**
  - Asignaturas: Codigo, Seccion, Periodo.
  - Estudiantes y matrículas: NumeroCuenta.
  - Docentes: nombre.
- **Concurrencia:** no hay control optimista; en las actualizaciones gana la última. Dos altas simultáneas con un mismo valor único → una 201 y la otra 409.
- **415:** una petición POST, PUT o PATCH sin `Content-Type: application/json` responde 415 (ProblemDetails). Con `application/json` y el cuerpo vacío o inválido responde 400.
- **Mensajes de validación (400):** en español. No exponen tipos ni mensajes internos de .NET.
- **Orden alfabético:** sigue la intercalación de la base (`Modern_Spanish_CI_AS`), no un orden binario.
- **Logs:**
  - Los records de petición y respuesta con datos personales (número de cuenta, nombre, correo) los muestran enmascarados en `ToString()`.
  - Con el nivel **Debug** activado para EF Core (nunca en producción), el evento `SaveChangesFailed` de una carrera de duplicados puede incluir el valor duplicado. Por eso EF Core no debe configurarse por debajo de Information fuera de un diagnóstico local.

### Matriz de permisos (Fase 4)
| Recurso | Anónimo | Estudiante | Docente | Administrador |
|---|---|---|---|---|
| `POST /api/auth/logout`, `logout-all` | 401 | ✅ | ✅ | ✅ |
| `GET /api/docentes` | 401 | 403 | 403 | ✅ |
| `GET /api/asignaturas`, `GET /api/asignaturas/{id}` | 401 | 403 | ✅ (solo las suyas; ajena → 404) | ✅ |
| `GET /api/asignaturas/{id}/matriculas` | 401 | 403 | ✅ (solo las suyas; ajena → 404) | ✅ |
| Escrituras de asignaturas, estudiantes y matrículas | 401 | 403 | 403 | ✅ |
| `GET /api/estudiantes`, `GET /api/estudiantes/{id}` | 401 | 403 | 403 | ✅ |

## Fase 5 – Simulador Canvas, adaptador y sincronización

> **No existe ninguna conexión real con Canvas.** El único proveedor es `CanvasSimulator`, que lee archivos JSON ficticios. Una integración real futura (`CanvasApiProvider`) solo tendría que implementar el mismo puerto.

### Puerto neutral (Application) – `ICanvasProvider`
```csharp
public interface ICanvasProvider
{
    string Proveedor { get; }   // "CanvasSimulator"
    Task<InstantaneaCanvas> ObtenerInstantaneaAsync(string periodo, CancellationToken ct);
}
public sealed record InstantaneaCanvas(string Proveedor, string Periodo, DateTime GeneradaEnUtc, bool Completa,
    TotalesDeclarados Totales, IReadOnlyList<CursoExterno> Cursos,
    IReadOnlyList<EstudianteExterno> Estudiantes, IReadOnlyList<InscripcionExterna> Inscripciones);
public sealed record TotalesDeclarados(int Cursos, int Estudiantes, int Inscripciones);
public sealed record CursoExterno(string IdExterno, string Codigo, string Nombre, string Seccion, string Periodo, string EmailDocente);
public sealed record EstudianteExterno(string IdExterno, string NumeroCuenta, string NombreCompleto, string EmailInstitucional);
public sealed record InscripcionExterna(string IdExterno, string IdCursoExterno, string IdEstudianteExterno, bool Activa);
```
- **Errores de lectura o de formato:** el proveedor lanza `ProveedorExternoException`, con un mensaje sin rutas absolutas ni datos personales.
- **Independencia:** el motor de sincronización solo conoce estos tipos neutrales. No conoce los nombres de campos de Canvas, los archivos ni el simulador. El formato tipo Canvas de los JSON es asunto exclusivo de `SimulatedCanvasProvider` (proyecto Integrations).

### Endpoints (solo **Administrador**; anónimo → 401; otro rol → 403)
| Método y ruta | Respuestas |
|---|---|
| `POST /api/integraciones/canvas/sincronizaciones` | **201** + `Location` + `SincronizacionDto`, siempre que la ejecución quede registrada, incluso con resultado `Fallida` · 400 (validación) · **409** si ya hay otra sincronización en curso (también queda registrada como `Fallida`) |
| `GET /api/integraciones/canvas/sincronizaciones` | 200, paginado (`pagina`, `tamano`), de la más reciente a la más antigua |
| `GET /api/integraciones/canvas/sincronizaciones/{id:int}` | 200 · 404 |

- Cuerpo de `POST`: `{ "periodo": "2026-III" }` (obligatorio, hasta 20 caracteres).
- `SincronizacionDto`: `{ id, proveedor, tipo: "Academica", periodo, inicioUtc, finUtc, resultado: "EnCurso"|"Exitosa"|"Fallida", resumen: { cursos: {creados, vinculados, sinCambios, omitidos}, estudiantes: {creados, vinculados, sinCambios, omitidos}, matriculas: {creadas, reactivadas, retiradas, sinCambios, omitidas} }, errores: [ { codigo, entidad, idExterno, detalle } ], advertencias: [ ... ] }`. El resumen se guarda como JSON en `integracion.Sincronizaciones.Detalle`.
- Los `errores` y `advertencias` nunca incluyen correos ni números de cuenta en claro: solo el `idExterno` del simulador y textos genéricos.

### Reglas de sincronización (decisiones aprobadas por el usuario)
1. **Solo el Administrador** ejecuta la sincronización.
2. **Cursos → Asignaturas:**
   - Búsqueda: primero el vínculo (`CanvasSimulator`, `Asignatura`, `IdExterno`); si no hay, la clave única (`Codigo`, `Seccion`, `Periodo`). Si se encuentra por la clave, se **vincula**.
   - Si no existe: se crea, solo si `EmailDocente` coincide con el correo de un **Docente existente**. Si no coincide, el curso y sus inscripciones se **omiten** con el error `DOCENTE_NO_ENCONTRADO`. Nunca se crean docentes ni cuentas.
3. **Estudiantes:**
   - Búsqueda: primero el vínculo; si no hay, `NumeroCuenta` y luego `EmailInstitucional`.
     - Si coincide **un solo** estudiante, se **vincula** sin modificar sus datos.
     - Si el número de cuenta y el correo apuntan a estudiantes **distintos**, se omite con el error `CONFLICTO_IDENTIDAD`.
   - Si no existe: se crea el estudiante, activo y sin usuario, con su vínculo.
4. **Nunca se sobrescriben datos académicos existentes** (asignaturas ni estudiantes, vinculados o creados antes). Las diferencias con el origen se informan como `advertencias` (`DIFERENCIA_DATOS`), sin aplicarse.
5. **Matrículas:**
   - Inscripción activa:
     - si no hay matrícula, se crea `Activa` y se registra un vínculo `Matricula`, que la marca como **administrada por la sincronización**;
     - si hay una `Retirada` **administrada**, se reactiva;
     - si hay una `Retirada` creada a mano, no se toca (advertencia);
     - si ya está `Activa`, sin cambios. No se "adopta" una matrícula manual.
   - Si el estudiante o la asignatura están inactivos localmente, se omite (`ENTIDAD_INACTIVA`).
   - Inscripción inactiva, o ausente en un curso presente en la instantánea: se marca `Retirada` **solo si la matrícula es administrada**. Las matrículas manuales nunca se retiran.
6. **Protección contra retiros masivos o datos incompletos:**
   - **Se aborta toda la sincronización**, con resultado `Fallida` y **ningún cambio**, si:
     - falla la lectura o el formato;
     - `Completa = false`;
     - los totales declarados no coinciden con los recibidos;
     - el `Periodo` de la instantánea no coincide con el solicitado;
     - no hay cursos;
     - hay identificadores externos duplicados;
     - una inscripción apunta a un curso o estudiante inexistente en la instantánea.
   - Los cursos que **no aparecen** en la instantánea no sufren ningún retiro.
   - **Umbral por curso:** si los retiros de un curso superan el **50 %** de sus matrículas administradas activas **y** son más de 2, se cancelan los retiros de ese curso (advertencia `RETIRO_MASIVO_BLOQUEADO`) y se aplica el resto. El umbral se configura en `Integrations:Canvas:UmbralRetiroPorcentaje` y `UmbralRetiroMinimo`.
7. **Transacción y concurrencia:**
   - Se registra la bitácora `EnCurso` (confirmada).
   - Todos los cambios académicos van en **una sola transacción**: o se aplica todo o nada.
   - Exclusión mutua con `sp_getapplock` (recurso `AulaCheck:CanvasSync`, modo exclusivo, sin espera): una segunda ejecución simultánea responde **409** y queda registrada como `Fallida`.
   - Si ocurre un error inesperado o una violación de unicidad por una edición manual simultánea, se revierte todo, el resultado es `Fallida` y el error queda en `errores`.
   - Una bitácora que siga `EnCurso` cuando se obtiene el bloqueo se considera **interrumpida** y se marca `Fallida`.
8. **Idempotencia:** una segunda ejecución con la misma instantánea no produce creaciones, vinculaciones, reactivaciones ni retiros: todo `sinCambios`. Los datos académicos quedan idénticos.
9. **Resultado `Exitosa`:** se aplicó la transacción, aunque haya `errores` u `omitidos` de elementos individuales. Sin migración, los únicos valores son `EnCurso`, `Exitosa` y `Fallida`.

### Precisiones de la Fase 5 (revisadas después de la implementación)
- **`Detalle` de la bitácora:** JSON `{ periodo, resumen, errores, advertencias }`. El periodo se registra desde el estado `EnCurso`.
- **Cierre `Exitosa`:** se registra **dentro** de la misma transacción de los cambios, justo antes del commit. Nunca queda una ejecución aplicada como `EnCurso`.
- **Abortos adicionales de la instantánea** (`Fallida` sin cambios):
  - datos que no cumplen las longitudes o el formato del dominio (`DATOS_INVALIDOS`);
  - claves naturales duplicadas dentro de la instantánea (`CLAVE_DUPLICADA`);
  - un curso con un periodo distinto al solicitado.
- **Códigos:**
  - Por elemento: `DOCENTE_NO_ENCONTRADO`, `CONFLICTO_IDENTIDAD`, `ENTIDAD_INACTIVA`, `VINCULO_EXISTENTE`, `VINCULO_INVALIDO`; advertencias `DIFERENCIA_DATOS`, `MATRICULA_MANUAL_RETIRADA`, `RETIRO_MASIVO_BLOQUEADO`.
  - De aborto: `LECTURA_FALLIDA`, `INSTANTANEA_INCOMPLETA`, `TOTALES_NO_COINCIDEN`, `PERIODO_NO_COINCIDE`, `SIN_CURSOS`, `ID_EXTERNO_DUPLICADO`, `CLAVE_DUPLICADA`, `REFERENCIA_INEXISTENTE`, `DATOS_INVALIDOS`, `INSTANTANEA_INVALIDA`.
  - De ejecución: `SINCRONIZACION_EN_CURSO` (409), `INTERRUMPIDA`, `CONFLICTO_CONCURRENTE`, `ERROR_INESPERADO`, `CANCELADA`.
  - `entidad` toma los valores Curso, Estudiante, Inscripcion, Instantanea o Sincronizacion.
- **Conteo de matrículas:**
  - Cuentan en `sinCambios`: una inscripción inactiva sin matrícula, con matrícula ya retirada o con matrícula manual, y una matrícula ya activa aunque la entidad esté inactiva.
  - Cuentan en `omitidas`: una matrícula manual retirada con inscripción activa, los retiros cancelados por el umbral, y las inscripciones de cursos o estudiantes omitidos.
- **Umbral de retiro:** se bloquea si `retiros > UmbralRetiroMinimo` **y** `retiros × 100 > matrículasAdministradasActivas × UmbralRetiroPorcentaje`. Los estudiantes locales que podrían corresponder a uno omitido por conflicto quedan protegidos y nunca se retiran.
- **Docentes:** se emparejan por el correo de su usuario (sin distinguir mayúsculas, según la intercalación de la base).
- **GET:** solo devuelve ejecuciones de tipo `Academica`, ordenadas por `InicioUtc` y luego por `Id`, de la más reciente a la más antigua.
- **Momento de la validación:** la instantánea se lee y se valida **antes** de pedir el bloqueo. Si otra ejecución marcó esta como interrumpida antes de obtener el bloqueo, esta responde 409 sin aplicar nada.
- **Formato del periodo:** la API solo exige que sea obligatorio y de hasta 20 caracteres (400 si no se cumple). Si el simulador rechaza el formato (solo admite letras, dígitos y guiones, para impedir la navegación de rutas), la ejecución queda registrada: **201** `Fallida` con `LECTURA_FALLIDA` y sin rutas en el detalle.
- **Cierre condicional de la bitácora:** se cierra con `UPDATE … WHERE Resultado = 'EnCurso'`, así que un cierre nunca pisa a otro. Si el cierre `Exitosa` no afecta a la fila (otra petición ya la cerró), la transacción completa se revierte y la respuesta es 409. Si el bloqueo se obtuvo pero el resultado quedó vacío (reintento después de un commit ya hecho), se relee la bitácora: `Exitosa` → 201 con ese detalle; `Fallida` → 409.
- **Errores de guardado:** una violación de clave foránea durante la aplicación se registra como `CONFLICTO_CONCURRENTE`; una violación de restricción CHECK, como `ERROR_INESPERADO`. En ningún caso se exponen nombres de restricciones ni valores.
- **Vínculos huérfanos:** la API no permite borrar entidades con vínculo externo (409). Si se borran por SQL, la sincronización da `VINCULO_INVALIDO` de forma permanente. La recuperación es manual: [docs/integracion/canvas-vinculos-huerfanos.md](integracion/canvas-vinculos-huerfanos.md).

### Datos del simulador (`simulators/data/canvas/`)
- JSON con formato **tipo Canvas** (cursos, usuarios, inscripciones y un `manifest.json` con `simulado: true`, `completo` y `totales`). Son **ficticios**.
- Incluyen los 3 cursos y 10 estudiantes demo, con los mismos `SIM-CANVAS-COURSE-100x` / `SIM-CANVAS-USER-200x` de los vínculos existentes, así que se **reconocen** sin duplicarse.
- Incluyen además algunos estudiantes e inscripciones nuevos: nombre `[DEMO] `, correo `@demo.aulacheck.test` y número de cuenta `DEMO-1xxx`.
- La ruta de los datos es configurable (`Integrations:Canvas:RutaDatos`), relativa a la raíz del contenido.
- **Sin cambios de esquema:** se usan `integracion.VinculosExternos` (TipoEntidad `Asignatura`/`Estudiante`/`Matricula`) e `integracion.Sincronizaciones`, que ya existen.

### Secretos
- `Jwt:SigningKey` **no** se guarda en archivos versionados.
- En desarrollo vive en `backend/src/AulaCheck.Api/appsettings.Development.local.json` (ignorado por Git), que genera `scripts/new-jwt-key.ps1`.
- La API **no arranca** si falta la clave o si mide menos de 32 bytes.
- No se usan user-secrets ni variables de entorno globales: ambos viven fuera del proyecto (política de aislamiento).
- **Logs:** nunca se registran contraseñas, tokens, hashes ni la cabecera `Authorization`. Los intentos fallidos se registran con el correo enmascarado (`do***@demo.aulacheck.test`).
