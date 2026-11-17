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

## Fase 6 – Sesiones de clase, reglas, recurrencia y auditoría

> Las sesiones son **académicas** (esquema `academico`). No conocen Zoom: la reunión simulada y sus eventos llegan en la Fase 7 (`integracion.ReunionesVirtuales`). El cálculo de asistencia es de la Fase 8. Esta fase **no** lo implementa; solo deja persistidos `ToleranciaMinutos` y `PorcentajeMinimo`, que lo alimentarán.

### Reglas generales
- **Autenticación y seguridad:** las mismas de las fases 3 y 4 (JWT, usuario activo, sello, revocación y RBAC).
- **Fechas:**
  - La API recibe y devuelve instantes **UTC** en ISO 8601. La entrada debe incluir `Z` o un desfase; sin zona → 400. Se convierten y se guardan en UTC.
  - Las fechas reales (`InicioRealUtc`, `FinRealUtc`) y las de auditoría las fija **el servidor** (`TimeProvider`). El cliente nunca las envía.
- **Zona horaria académica:** la recurrencia se expresa en hora local. La zona se configura en `Sesiones:ZonaHoraria` (por defecto `America/Tegucigalpa`). El cliente no la puede cambiar.
- **Errores** (mismo estilo que la Fase 4):
  - 400: validación.
  - 404: no existe, o el usuario **no tiene acceso** (asignatura ajena o sin matrícula activa). Así no se revela que existe.
  - 409: conflicto de estado, de horario, de duplicado o de concurrencia. ProblemDetails con un `detail` en español y la extensión `codigo`, más `estadoActual` cuando aplica.
  - 422: regla de negocio, por ejemplo una asignatura inactiva o una ventana de inicio no permitida.
- **Listados paginados:** igual que en la Fase 4 (`?pagina`, `?tamano`, respuesta `{items,total,pagina,tamano}`).

### Estados y transiciones
```
Programada ──iniciar──▶ EnCurso ──finalizar──▶ Finalizada ──(Fase 8)──▶ Procesada
     │
     └──cancelar──▶ Cancelada
```
- **Permitidas:** solo `Programada → EnCurso` (iniciar), `EnCurso → Finalizada` (finalizar) y `Programada → Cancelada` (cancelar). `Procesada` la usará el motor de la Fase 8; esta fase no la expone.
- **Cualquier otra transición → 409** `TRANSICION_NO_PERMITIDA`, con `estadoActual`, sin cambios en la base. Esto incluye:
  - iniciar dos veces;
  - finalizar una sesión que no está en curso;
  - cancelar una sesión en curso, finalizada o cancelada.
- **Solicitudes repetidas:** las transiciones **no** son idempotentes a propósito. La primera responde 200; las repeticiones, 409 `TRANSICION_NO_PERMITIDA`. Ante solicitudes simultáneas, exactamente una tiene éxito y las demás reciben 409.
- **Edición:** solo en `Programada`. En cualquier otro estado → 409 `SESION_NO_EDITABLE`.
- **Inicio:**
  - Solo es manual. No hay procesos automáticos ni servicios programados que cambien estados.
  - Ventana permitida: desde `InicioProgramadoUtc − Sesiones:MinutosAnticipacionInicio` (60 por defecto) hasta `FinProgramadoUtc`. Fuera de ella → 422 `FUERA_DE_VENTANA`. Una sesión cuya hora ya pasó sin iniciarse se cancela.
  - La asignatura debe estar activa; si no → 422 `ASIGNATURA_INACTIVA`.
  - El docente de la asignatura no puede tener otra sesión `EnCurso`; si la tiene → 409 `DOCENTE_CON_SESION_EN_CURSO`.
- **Finalización:** es manual. `FinRealUtc` es la hora del servidor y es ≥ `InicioRealUtc`. Se permite finalizar antes de la hora programada.
- **Cancelación:** solo desde `Programada`. Acepta un `motivo` opcional (≤ 500), que se guarda en la auditoría. Se permite con la asignatura inactiva.

### Validación de horarios
- `FinProgramadoUtc > InicioProgramadoUtc`. Duración entre **15 y 480 minutos**.
- `InicioProgramadoUtc` debe ser **futuro** respecto de la hora del servidor, al crear y al editar → 422 `INICIO_EN_PASADO`.
- **Conflictos de horario (409 `CONFLICTO_HORARIO`):**
  - Se busca solapamiento (intervalos semiabiertos `[inicio, fin)`) con las sesiones **no canceladas** de **todas** las asignaturas del mismo docente (el docente actual de cada asignatura).
  - Se aplica al crear, al editar (excluyendo la propia sesión) y en cada sesión de una recurrencia.
  - El `detail` incluye los Id y los horarios en conflicto (sin datos personales).
- **Sin duplicados:** índice único filtrado (`AsignaturaId`, `InicioProgramadoUtc`) `WHERE Estado <> 'Cancelada'`. Respalda en la base la regla anterior.
- **Serialización:** todas las escrituras sobre sesiones de un docente se serializan con `sp_getapplock` `AulaCheck:Sesiones:Docente:{docenteId}` (Exclusive, Transaction), con espera máxima de 10 s. Esto incluye crear, recurrencia, editar, iniciar, finalizar y cancelar. Así, la comprobación de conflictos y la de "una sola sesión en curso" son seguras ante concurrencia. Si se agota la espera → 409 `OPERACION_CONCURRENTE` (reintentable).
- **Transiciones atómicas:** `UPDATE … WHERE Id = @id AND Estado = @esperado`. Si afecta 0 filas, se relee la sesión: 404 si no existe; si no, 409 con el `estadoActual`.

### Parámetros de asistencia
- Predeterminados por asignatura: `ToleranciaMinutosPredeterminada` (0–60, por defecto 10) y `PorcentajeMinimoPredeterminado` (0–100, 2 decimales, por defecto 75). Las asignaturas existentes, incluidas las importadas por CanvasSimulator, reciben esos valores.
- **Por sesión:**
  - Al crear (también en la recurrencia), cada parámetro que se omite toma el valor predeterminado **vigente** de la asignatura y se **copia** a la sesión.
  - `parametrosPersonalizados = true` si se envió al menos uno.
  - Al editar, enviar `null` en ambos vuelve a copiar los valores predeterminados vigentes (`parametrosPersonalizados = false`).
- **Cambiar los predeterminados** de una asignatura **no** modifica ninguna sesión existente. Esto protege el historial; solo afecta a las sesiones que se creen después.
- La Fase 8 leerá `ToleranciaMinutos` y `PorcentajeMinimo` **de la sesión**.

### Programación recurrente
- `POST /api/asignaturas/{id}/sesiones/recurrentes`, con este cuerpo:
  ```json
  { "titulo": "Programación Móvil I", "fechaInicio": "2026-11-16", "fechaFin": "2027-02-26",
    "diasSemana": ["Lunes","Miercoles"], "horaInicio": "19:00", "duracionMinutos": 100,
    "toleranciaMinutos": null, "porcentajeMinimo": null }
  ```
- **Validaciones:**
  - `fechaInicio ≤ fechaFin`, con un rango de **hasta 183 días**.
  - `diasSemana` sin repetidos, valores `Lunes`…`Domingo` (sin tilde; se distinguen mayúsculas).
  - `horaInicio` en formato `HH:mm`; `duracionMinutos` de 15 a 480.
  - Se generan **como máximo 100** sesiones. Si se generan 0 (ningún día cae en el rango) → 400. Si se superan 100 → 422 `LIMITE_RECURRENCIA`.
- **Generación:**
  - Una sesión por cada fecha del rango cuyo día esté en `diasSemana`, a `horaInicio` hora local de la zona académica, convertida a UTC.
  - Una hora local inexistente o ambigua por cambio de horario → 422 `HORA_LOCAL_INVALIDA` (Honduras no tiene horario de verano, pero la regla queda definida).
  - Todas deben ser futuras; si no → 422 `INICIO_EN_PASADO`.
- **Todo o nada:** si **cualquier** sesión generada choca con otra existente → 409 `CONFLICTO_HORARIO`, con la lista de conflictos (máximo 20 en el `detail`), y **no** se crea ninguna. Una solicitud repetida choca consigo misma: 409 y ningún duplicado.
- **Resultado:**
  - Cada sesión queda **independiente**, con su propio Id y estado, y un `serieId` (GUID) común que solo sirve para agruparlas y consultarlas.
  - No existe edición "de la serie": cada sesión se edita o cancela por separado.
  - Nunca se modifican sesiones existentes ni históricas.
- **Respuesta:** **201**, `Location: /api/sesiones?serieId={serieId}`, cuerpo `{ serieId, total, sesiones: [SesionDto] }`.
- **Auditoría:** una entrada `Creada` por sesión, con el `serieId` en el detalle. Todo va en una sola transacción.

### Auditoría
- Tabla `academico.AuditoriaSesiones`. Columnas:
  - `Id` bigint;
  - `SesionClaseId` FK (NO ACTION);
  - `Accion` (`Creada`, `Modificada`, `Iniciada`, `Finalizada`, `Cancelada`);
  - `UsuarioId` FK→Usuarios;
  - `FechaUtc`;
  - `Detalle` nvarchar(4000) JSON.
- **Detalle:**
  - `Creada`: los valores iniciales y `serieId` si aplica.
  - `Modificada`: solo los campos cambiados, `{campo:{antes,despues}}`.
  - `Cancelada`: `motivo`.
  - `Iniciada` y `Finalizada`: la hora real.
  - **Nunca** incluye tokens, contraseñas, hashes, correos, números de cuenta ni la cabecera `Authorization`.
- La operación y su entrada de auditoría se guardan en la **misma transacción**: o se confirman ambas o ninguna.
- Un `PUT` sin cambios efectivos responde 200 y **no** registra auditoría.
- No hay `DELETE` de sesiones (se cancelan), así que la auditoría nunca queda huérfana.

### DTO
- `SesionDto = { id, asignatura: { id, codigo, nombre, seccion, periodo }, titulo, inicioProgramadoUtc, finProgramadoUtc, inicioRealUtc|null, finRealUtc|null, estado, toleranciaMinutos, porcentajeMinimo, parametrosPersonalizados, serieId|null }`
- `AuditoriaSesionDto = { id, sesionId, accion, usuario: { id, nombreCompleto, rol }, fechaUtc, detalle (objeto JSON) }`
- `ParametrosAsistenciaDto = { toleranciaMinutosPredeterminada, porcentajeMinimoPredeterminado }`. `AsignaturaDto` agrega estos dos campos (cambio aditivo).

### Endpoints
| Método y ruta | Roles | Respuestas |
|---|---|---|
| `GET /api/sesiones` | Administrador (todas) · Docente (las de sus asignaturas) · Estudiante (las de asignaturas con matrícula **Activa**) | 200 paginado. Filtros `?asignaturaId=`, `?estado=`, `?desde=`, `?hasta=` (instantes UTC sobre `InicioProgramadoUtc`, `desde ≤ inicio < hasta`), `?serieId=`. Orden: `InicioProgramadoUtc`, `Id` |
| `GET /api/sesiones/{id}` | Igual que el anterior | 200 · 404 (no existe o sin acceso) |
| `POST /api/asignaturas/{id}/sesiones` | Administrador · Docente (dueño) | 201 + Location `/api/sesiones/{id}` · 400 · 404 · 409 (`CONFLICTO_HORARIO`, `OPERACION_CONCURRENTE`) · 422 (`ASIGNATURA_INACTIVA`, `INICIO_EN_PASADO`) |
| `POST /api/asignaturas/{id}/sesiones/recurrentes` | Administrador · Docente (dueño) | 201 · 400 · 404 · 409 · 422 (`LIMITE_RECURRENCIA`, `HORA_LOCAL_INVALIDA`, `ASIGNATURA_INACTIVA`, `INICIO_EN_PASADO`) |
| `PUT /api/sesiones/{id}` | Administrador · Docente (dueño) | 200 · 400 · 404 · 409 (`SESION_NO_EDITABLE`, `CONFLICTO_HORARIO`, `OPERACION_CONCURRENTE`) · 422 |
| `POST /api/sesiones/{id}/iniciar` | Administrador · Docente (dueño) | 200 `SesionDto` · 404 · 409 (`TRANSICION_NO_PERMITIDA`, `DOCENTE_CON_SESION_EN_CURSO`, `OPERACION_CONCURRENTE`) · 422 (`FUERA_DE_VENTANA`, `ASIGNATURA_INACTIVA`) |
| `POST /api/sesiones/{id}/finalizar` | Administrador · Docente (dueño) | 200 · 404 · 409 |
| `POST /api/sesiones/{id}/cancelar` | Administrador · Docente (dueño) | 200 · 400 · 404 · 409 |
| `GET /api/sesiones/{id}/auditoria` | Administrador · Docente (dueño) | 200 `[AuditoriaSesionDto]`, de la más antigua a la más reciente · 404 |
| `GET /api/auditoria/sesiones` | Administrador | 200 paginado `AuditoriaSesionDto`, de la más reciente a la más antigua. Filtros `?asignaturaId=`, `?sesionId=`, `?usuarioId=`, `?accion=`, `?desde=`, `?hasta=` |
| `GET /api/asignaturas/{id}/parametros-asistencia` | Administrador · Docente (dueño) | 200 · 404 |
| `PUT /api/asignaturas/{id}/parametros-asistencia` | Administrador | 200 · 400 · 404 |

**Cuerpos:**
- `POST` de sesión: `{ titulo (≤150), inicioProgramadoUtc, finProgramadoUtc, toleranciaMinutos?: 0–60, porcentajeMinimo?: 0–100 }`.
- `PUT` de sesión: el mismo cuerpo. No se puede cambiar la asignatura; `toleranciaMinutos` y `porcentajeMinimo` admiten `null`.
- `cancelar`: `{ motivo?: (≤500) }`. Se acepta un cuerpo vacío o sin `Content-Type`.
- `iniciar` y `finalizar`: sin cuerpo.
- `PUT parametros-asistencia`: `{ toleranciaMinutosPredeterminada: 0–60, porcentajeMinimoPredeterminado: 0–100 }` (ambos obligatorios).

**Orden de comprobación:**
1. 401 o 403 por rol.
2. 400 por validación.
3. 404 por existencia o acceso.
4. 422 por reglas de negocio.
5. 409 por estado, conflicto o concurrencia.

**Accesos:**
- Un Docente sobre una sesión o asignatura **ajena** → 404.
- Un Estudiante en cualquier escritura → **403** (por rol).
- Un Estudiante en `GET /api/sesiones/{id}` de una asignatura sin matrícula activa → 404.
- Un Estudiante en la auditoría o en los parámetros → 403.

### Precisiones de la Fase 6 (revisadas después de la implementación)
- **Orden en `PUT`, `iniciar`, `finalizar` y `cancelar`:** el conflicto de **estado** (409 `SESION_NO_EDITABLE` o `TRANSICION_NO_PERMITIDA`) se comprueba **antes** que las reglas 422. Por ejemplo, iniciar una sesión cancelada siempre responde 409, aunque además esté fuera de la ventana.
- **Orden de los 422 en `iniciar`:** `ASIGNATURA_INACTIVA` antes que `FUERA_DE_VENTANA`.
- **Edición de una sesión vencida:** una sesión `Programada` cuyo inicio ya pasó no se puede editar (422 `INICIO_EN_PASADO`), ni siquiera el título. Solo se puede cancelar.
- **`PUT` sin parámetros:** omitir `toleranciaMinutos` y `porcentajeMinimo` (o enviarlos en `null`) vuelve a copiar los predeterminados vigentes. Un cliente que quiera conservarlos debe reenviar los valores actuales.
- **Rangos inclusivos:**
  - recurrencia: `fechaFin − fechaInicio + 1 ≤ 183` días;
  - ventana de inicio: `inicioProgramado − anticipación ≤ ahora ≤ finProgramado`.
- **`PUT` con la asignatura inactiva:** está permitido. El conflicto de horario solo se evalúa si cambia el horario.
- **`finalizar`:** `FinRealUtc = max(ahora, InicioRealUtc)`.
- **Filtros `desde > hasta`:** página vacía, no 400.
- **Formatos de la recurrencia:** `fechaInicio` y `fechaFin` en `yyyy-MM-dd`; `horaInicio` en `HH:mm` (00–23 y 00–59).
- **Fechas sin zona** (en el cuerpo o en la consulta) → 400.
- **`cancelar`:** se acepta sin cuerpo, con o sin `Content-Type`. Un cuerpo no vacío sin `Content-Type: application/json` → 415, igual que en la Fase 4.
- **Pérdida del acuse del COMMIT:** si el reintento automático de EF repite una operación ya confirmada, la respuesta es 409, nunca un duplicado.
- **Cambio de docente durante la espera del bloqueo:** 409 `OPERACION_CONCURRENTE`.

### Matriz de permisos (Fase 6)
| Recurso | Anónimo | Estudiante | Docente | Administrador |
|---|---|---|---|---|
| `GET /api/sesiones`, `GET /api/sesiones/{id}` | 401 | ✅ (matrícula activa; sin ella → 404) | ✅ (las suyas; ajena → 404) | ✅ |
| Crear, recurrencia, editar, iniciar, finalizar y cancelar | 401 | 403 | ✅ (las suyas; ajena → 404) | ✅ |
| `GET /api/sesiones/{id}/auditoria` | 401 | 403 | ✅ (las suyas; ajena → 404) | ✅ |
| `GET /api/auditoria/sesiones` | 401 | 403 | 403 | ✅ |
| `GET .../parametros-asistencia` | 401 | 403 | ✅ (las suyas; ajena → 404) | ✅ |
| `PUT .../parametros-asistencia` | 401 | 403 | 403 | ✅ |

### Cambios de datos (migración `Fase6SesionesYAuditoria`, aditiva)
- `academico.Asignaturas`:
  - `+ ToleranciaMinutosPredeterminada int NOT NULL DEFAULT 10`, con CHECK 0–60;
  - `+ PorcentajeMinimoPredeterminado decimal(5,2) NOT NULL DEFAULT 75`, con CHECK 0–100.
- `academico.SesionesClase`:
  - el CHECK de `Estado` agrega `Cancelada` (solo amplía el dominio de valores);
  - `+ ParametrosPersonalizados bit NOT NULL DEFAULT 0`;
  - `+ SerieId uniqueidentifier NULL`, con índice;
  - `+` índice único filtrado `UX_SesionesClase_Asignatura_Inicio` (`AsignaturaId`, `InicioProgramadoUtc`) `WHERE Estado <> 'Cancelada'`.
- `+ academico.AuditoriaSesiones`, con índices (`SesionClaseId`, `FechaUtc`) y (`FechaUtc`).
- **Sin** borrados ni cambios de datos existentes. Las 2 sesiones demo conservan sus valores.
- `Sesiones:ZonaHoraria` y `Sesiones:MinutosAnticipacionInicio` van en `appsettings.json` y se validan al arrancar.

### Fuera de alcance (Fase 6)
- Reuniones de Zoom simuladas e ingesta (Fase 7).
- Cálculo de asistencia y el estado `Procesada` (Fase 8).
- Reportes (Fase 9).
- Edición o cancelación en bloque de una serie.
- Feriados.
- Reasignar las sesiones cuando cambia el docente de una asignatura. Las comprobaciones usan el docente **actual** de la asignatura; es una limitación conocida.
- La mitigación de enumeración (ADR 0003).

## Fase 7 – Simulador Zoom, ingesta de eventos y participaciones

> **No existe ninguna conexión real con Zoom.** El único proveedor es `ZoomSimulator`, con escenarios JSON ficticios. Una integración real futura (`ZoomWebhookAdapter`) solo tendría que producir los mismos eventos normalizados. Esta fase **no** calcula la asistencia (Fase 8): solo deja los intervalos de conexión en `academico.Participaciones`.

### Puerto neutral (Application) – `IMeetingEventSource`
```csharp
public interface IMeetingEventSource
{
    string Proveedor { get; }                                   // "ZoomSimulator"
    IReadOnlyList<EscenarioReunion> ListarEscenarios();
    LoteEventosReunion ObtenerEscenario(string nombre, ContextoReunion contexto);
    LoteEventosReunion GenerarAleatorio(ParametrosGeneracion parametros, ContextoReunion contexto);
}
public sealed record ContextoReunion(string IdReunionExterna, DateTime InicioRealUtc, DateTime FinEfectivoUtc,
    ModoTiempo Modo, IReadOnlyList<ParticipanteConocido> Matriculados);   // FinEfectivo = FinReal ?? ahora
public enum ModoTiempo { Escalado, Real }
public sealed record ParticipanteConocido(string NombreCompleto, string EmailInstitucional);
public sealed record EscenarioReunion(string Nombre, string Descripcion, int DuracionNominalMinutos, int Participantes, int Eventos);
public sealed record LoteEventosReunion(string Proveedor, string IdReunionExterna, IReadOnlyList<EventoReunionExterno> Eventos);
public sealed record EventoReunionExterno(TipoEventoReunion Tipo, string IdParticipante, string NombreMostrado,
    string? Email, DateTime OcurridoEnUtc);
public enum TipoEventoReunion { ParticipantJoined, ParticipantLeft }
public sealed record ParametrosGeneracion(int Semilla, int Participantes, int PorcentajeNoIdentificados, int ReconexionesMaximas);
```
- **Independencia:**
  - El motor de ingesta solo conoce estos tipos.
  - Se almacenan como `Ingreso` y `Salida`, los valores de `TipoEventoParticipante`.
  - El formato tipo Zoom de los JSON (`participant_joined`/`participant_left`) es asunto exclusivo de `SimulatedZoomProvider`.
- **Tiempos de los escenarios:** se expresan como **desfases en minutos** respecto del inicio real de la sesión.
  - `Real`: `t = InicioReal + desfase`.
  - `Escalado` (por defecto, para demostraciones): `t = InicioReal + desfase / DuracionNominal × (FinEfectivo − InicioReal)`. La forma del escenario se conserva aunque la clase de demostración dure pocos minutos.
- **Participantes de los escenarios:** usan **marcadores** (`{matriculado:1}`, `{matriculado:2}`…). En la ejecución se sustituyen por los estudiantes con matrícula activa en la asignatura (orden por `NumeroCuenta`), o por correos ficticios `@invitado.zoom.test` para los no identificados. Así, ningún escenario guarda datos personales.
- **Generador aleatorio** (`System.Random` con semilla, reproducible):
  - límites: `Participantes` 1–60, `PorcentajeNoIdentificados` 0–50, `ReconexionesMaximas` 0–5;
  - como máximo 500 eventos.
  - La misma semilla con el mismo contexto produce exactamente los mismos eventos.

### Escenarios (`simulators/data/zoom/`)
| Nombre | Comportamiento |
|---|---|
| `asistencia-normal` | Todos entran al inicio y salen al final |
| `llegada-tarde` | Algunos entran después de la tolerancia |
| `reconexiones` | Salidas y reingresos varios |
| `salida-temprana` | Algunos salen mucho antes del fin |
| `no-identificados` | Participantes con correo desconocido o sin correo |
| `eventos-duplicados` | El mismo evento enviado varias veces |
| `eventos-desordenados` | Eventos en orden no cronológico |
| `salida-sin-entrada` | Una salida sin ingreso previo |
| `conectado-al-finalizar` | Participantes sin salida al terminar |

### Ingesta (reglas)
1. **Reunión:** cada sesión tiene a lo sumo una reunión (`UNIQUE SesionClaseId`).
   - El lote debe indicar el `IdReunionExterna` y el `Proveedor` de esa reunión. Si no existe o no coincide → 404 o 422 `REUNION_NO_CORRESPONDE`.
2. **Estado de la sesión:**
   - Se admiten eventos si está `EnCurso`, o si está `Finalizada` y `ahora ≤ FinRealUtc + 15 min` (`Zoom:MargenEventosTardiosMinutos`).
   - `Programada` o `Cancelada` → 422 `SESION_NO_ACTIVA`, sin guardar nada.
   - `Finalizada` fuera del margen: el lote se acepta, pero **cada** evento se guarda como `Rechazado` con `EVENTO_TARDIO` (rechazo auditable). Las participaciones no se modifican.
3. **Idempotencia:** `ClaveIdempotencia = {Proveedor}:{IdReunionExterna}:{IdParticipante}:{Ingreso|Salida}:{yyyyMMddTHHmmssZ}`, el mismo formato que los datos existentes.
   - Un evento con una clave ya guardada (o repetida dentro del lote) cuenta como `duplicado` y no se vuelve a guardar.
   - Dos eventos del mismo participante y tipo en el mismo segundo son el mismo evento.
4. **Ventana de cada evento** (`OcurridoEnUtc`):
   - Un evento posterior a la hora del servidor → `Rechazado` `EVENTO_FUTURO`.
   - Un evento anterior a `InicioReal − Sesiones:MinutosAnticipacionInicio` → `Rechazado` `FUERA_DE_HORARIO`.
   - Un `Ingreso` anterior a `InicioReal`, pero dentro de esa anticipación → `Aceptado`, y el intervalo empieza en `InicioReal` (`AJUSTADO_AL_INICIO`).
   - Con la sesión `Finalizada`:
     - un `Ingreso` posterior a `FinReal` → `Rechazado` `FUERA_DE_HORARIO`;
     - una `Salida` posterior a `FinReal` → `Aceptado`, y el intervalo termina en `FinReal` (`AJUSTADO_AL_FIN`).
5. **Trazabilidad:** todos los eventos recibidos (aceptados y rechazados, no los duplicados) se guardan **sin modificar** en `integracion.EventosParticipante`, con `Resultado` (`Aceptado`/`Rechazado`), `Anomalia` (código o `NULL`) y `ProcesadoEnUtc`.
6. **Emparejamiento:**
   - Un participante (`IdParticipanteExterno` dentro de una reunión) se identifica:
     - **(a)** por un **vínculo manual** de esa reunión, si existe;
     - **(b)** si no, por correo (el primero no nulo de sus eventos), comparado sin distinguir mayúsculas y sin espacios con `EmailInstitucional` de un estudiante **activo** con **matrícula Activa** en la asignatura de la sesión.
   - Sin coincidencia → `EstudianteId = NULL` (no identificado). El evento se conserva.
   - Nunca se asocia a estudiantes de otras asignaturas ni sin matrícula activa.
7. **Construcción de intervalos** (función pura y determinista):
   - Por participante identificado, con sus eventos `Aceptado` en orden cronológico; en el mismo instante, `Salida` antes que `Ingreso`.
   - `Ingreso` → abre un intervalo. Un `Ingreso` con el intervalo ya abierto → se ignora, `INGRESO_REPETIDO`.
   - `Salida` → cierra el intervalo abierto. Sin intervalo abierto → se ignora, `SALIDA_SIN_ENTRADA`; no se inventan intervalos.
   - Un intervalo que sigue abierto:
     - con la sesión `EnCurso` queda con `SalidaUtc = NULL`;
     - con la sesión `Finalizada` se cierra en `FinReal`.
   - Los intervalos de **todos** los participantes de un mismo estudiante (varios dispositivos o identificadores) se **unen** cuando se solapan o se tocan. El resultado es la lista definitiva de ese estudiante.
   - `reconexiones = intervalos − 1`. La Fase 8 lo usará.
8. **Reprocesamiento idempotente:** las participaciones de una sesión son **función** de sus eventos aceptados, sus vínculos y los horarios reales.
   - En cada ingesta, vinculación o reproceso se recalculan solo los estudiantes afectados y se **concilian**:
     - las filas idénticas no se tocan (conservan su Id);
     - las sobrantes se eliminan;
     - las faltantes se insertan;
     - las cambiadas (por ejemplo, el cierre de una salida) se actualizan.
   - Repetir cualquier operación produce exactamente el mismo resultado.
   - Las `Anomalia` de los eventos aceptados también se recalculan. Las de rechazo no cambian.
9. **Cierre al finalizar:** `POST /api/sesiones/{id}/finalizar` (Fase 6) cierra en `FinRealUtc` las participaciones abiertas de la sesión, en la misma transacción.
10. **Concurrencia:** toda ingesta, vinculación, reproceso y la finalización de la sesión toman `sp_getapplock` `AulaCheck:Zoom:Sesion:{sesionId}` (Exclusive, Transaction, 10 s). Si se agota la espera → 409 `OPERACION_CONCURRENTE`.
    - **Orden de bloqueos:** docente → sesión. Solo la finalización toma ambos; la ingesta nunca toma el del docente, así que no hay ciclos.
    - Todo en **una transacción**: eventos, anomalías y participaciones.
11. **Límites:**
    - cuerpo ≤ 256 KB (413);
    - ≤ 500 eventos por lote (400);
    - ≤ 5000 eventos guardados por reunión (422 `LIMITE_EVENTOS`);
    - textos con las longitudes del modelo; `IdReunionExterna` e `IdParticipante` con `[A-Za-z0-9._-]{1,64}`, **sin `:`**. El `:` es el separador de la clave de idempotencia; excluirlo hace imposibles las colisiones entre reuniones (D7-1). Con 64 + 64, la clave nunca supera los 200 caracteres de su columna; las columnas siguen en 100;
    - correo válido o `null`; fechas con zona.
12. **Eventos que lleguen con la asistencia ya procesada (Fase 8).** El clasificador ya produce el rechazo general `ASISTENCIA_PROCESADA`; no se puede alcanzar hasta que exista el estado `Procesada`. El reproceso lo define la Fase 8:
    - Una sesión `Procesada` se tratará como `Finalizada` a efectos de la ventana. Sus eventos se guardarán como `Rechazado` `ASISTENCIA_PROCESADA` y no modificarán participaciones.
    - Para incorporarlos hará falta un **reproceso explícito** de la asistencia (Fase 8), que dejará constancia en la auditoría del ajuste.

### Vinculación manual
- Tabla nueva `integracion.VinculosParticipante`:
  - `ReunionVirtualId`, `IdParticipanteExterno`, `EstudianteId`, `UsuarioId` y `FechaUtc`;
  - **UNIQUE** (`ReunionVirtualId`, `IdParticipanteExterno`).
- **Validaciones:**
  - el participante existe en la reunión y no está identificado (404 o 409 `PARTICIPANTE_YA_IDENTIFICADO`);
  - el estudiante existe, está activo y tiene matrícula **Activa** en la asignatura de la sesión (422 `ESTUDIANTE_NO_MATRICULADO`).
- Todo va en una transacción con el bloqueo de la sesión:
  - se guarda el vínculo;
  - se actualiza `EstudianteId` en los eventos de ese participante;
  - se reconstruyen los intervalos del estudiante;
  - se audita en `academico.AuditoriaSesiones` con la acción nueva **`ParticipanteVinculado`**. El `Detalle` lleva `{reunionId, idParticipanteExterno, estudianteId, eventos}`, sin correo ni nombre.
- **Restricciones:**
  - Se permite con la sesión `EnCurso` o `Finalizada`, sin el margen de 15 min: es una corrección del docente, no un evento externo.
  - No se permite en `Programada` ni en `Cancelada` (422).
  - Un vínculo **no** se puede deshacer en esta fase (pendiente registrado).

### Endpoints
| Método y ruta | Roles | Respuestas |
|---|---|---|
| `POST /api/sesiones/{id}/reunion` | Administrador · Docente (dueño) | 201 `ReunionDto` · 404 · 409 `REUNION_EXISTENTE` · 422 (`SESION_NO_ACTIVA` si está Finalizada, Procesada o Cancelada) |
| `GET /api/sesiones/{id}/reunion` | Administrador · Docente (dueño) | 200 · 404 |
| `GET /api/simulador/zoom/escenarios` | Administrador · Docente | 200 `[EscenarioDto]` |
| `POST /api/sesiones/{id}/simulador/zoom/escenarios/{nombre}` | Administrador · Docente (dueño) | 200 `IngestaResultadoDto` · 400 · 404 (sesión, reunión o escenario) · 409 · 422 |
| `POST /api/sesiones/{id}/simulador/zoom/aleatorio` | Administrador · Docente (dueño) | 200 · 400 · 404 · 409 · 422 |
| `POST /api/integraciones/zoom/eventos` | **Administrador** | 200 · 400 · 404 · 409 · 413 · 422 |
| `POST /api/sesiones/{id}/participaciones/reprocesar` | Administrador · Docente (dueño) | 200 `IngestaResultadoDto` (`recibidos` = 0) · 404 · 409 · 422 |
| `GET /api/sesiones/{id}/participaciones` | Administrador · Docente (dueño) | 200 `[ParticipacionEstudianteDto]` · 404 |
| `GET /api/sesiones/{id}/participantes-no-identificados` | Administrador · Docente (dueño) | 200 `[ParticipanteNoIdentificadoDto]` · 404 |
| `POST /api/sesiones/{id}/participantes-no-identificados/{idParticipante}/vincular` | Administrador · Docente (dueño) | 200 `IngestaResultadoDto` · 400 · 404 · 409 · 422 |
| `GET /api/sesiones/{id}/linea-tiempo` | Administrador · Docente (dueño) | 200 `[EventoLineaTiempoDto]` (cronológico, incluye los rechazados) · 404 |

- **Estudiante:** 403 en **todos** estos endpoints. **Anónimo:** 401. **Docente** sobre una sesión ajena → 404.
- **Cuerpos:**
  - Escenario: `{ modo?: "Escalado"|"Real" }`. El cuerpo puede estar vacío; el modo por defecto es `Escalado`.
  - Aleatorio: `{ semilla, participantes, porcentajeNoIdentificados, reconexionesMaximas, modo? }`.
  - Ingesta: `{ proveedor: "ZoomSimulator", idReunionExterna, eventos: [{ tipo: "ParticipantJoined"|"ParticipantLeft", idParticipante, nombreMostrado, email?, ocurridoEnUtc }] }`.
  - Crear reunión: `{ idReunionExterna? }`. Si se omite, se genera `SIM-ZOOM-S{sesionId}-{8 hex}`.
  - Vincular: `{ estudianteId }`.
- **DTO:**
  - `ReunionDto = { id, sesionId, proveedor, idReunionExterna, creadaEnUtc, eventos, simulada: true }`.
  - `IngestaResultadoDto = { sesionId, reunionId, recibidos, nuevos, duplicados, aceptados, rechazados, anomalias: [{ codigo, idParticipante, ocurridoEnUtc }], participaciones: { creadas, actualizadas, eliminadas, sinCambios }, noIdentificados }`.
  - `ParticipacionEstudianteDto = { estudianteId, numeroCuenta, nombreCompleto, intervalos: [{ id, entradaUtc, salidaUtc|null }], reconexiones, minutosConectadoBruto }`. Los minutos son la suma bruta de los intervalos, sin recortar; el cálculo real es de la Fase 8.
  - `ParticipanteNoIdentificadoDto = { idParticipanteExterno, nombreMostrado, email|null, eventos, primerEventoUtc }`. El correo se muestra solo aquí, al docente o al Administrador autorizados, para poder vincular.
  - `EventoLineaTiempoDto = { id, ocurridoEnUtc, recibidoEnUtc, tipo: "Ingreso"|"Salida", idParticipanteExterno, nombreMostrado, estudianteId|null, resultado, anomalia|null }`. No incluye el correo.
- **Orden de comprobación:** 401/403 → 413 → 400 → 404 → 422 → 409.
- **Logs:** los correos de los participantes se enmascaran. Nunca se registran los cuerpos completos.

### Precisiones de la Fase 7 (revisadas después de la implementación)
- **`IngestaResultadoDto`** agrega `participantesOmitidos`: participantes del escenario omitidos porque no había suficientes matriculados; fuera de los escenarios vale 0.
- **Errores del simulador:**
  - `ESCENARIO_NO_ENCONTRADO` → 404;
  - `PARAMETROS_INVALIDOS` → 400;
  - `CONTEXTO_INVALIDO` → 422;
  - una lectura fallida o un formato inválido del escenario (o un lote del simulador que no supera las validaciones de ingesta) → **500** `ERROR_SIMULADOR`, sin detalles internos.
- **`REUNION_EXISTENTE` (409):** también se devuelve si el `idReunionExterna` pedido ya pertenece a otra sesión.
- **Orden de comprobación:**
  - en los escenarios, el 404 por escenario inexistente se comprueba antes que el 422 por estado;
  - en la vinculación, el 422 por estado va antes que el 404 del participante.
- **Identidad:**
  - el primer correo no nulo se toma de todos los eventos del participante;
  - un correo compartido por dos estudiantes matriculados no identifica a nadie;
  - un vínculo manual con un estudiante que ya no tiene matrícula activa deja de identificar.
- **Participante no identificado:** sin vínculo y con todos sus eventos sin `EstudianteId`. Si ya está identificado → 409.
- **Rechazo general** (`EVENTO_TARDIO`, `ASISTENCIA_PROCESADA`): solo se guardan los eventos nuevos como `Rechazado`; no cambia nada más.
- **`minutosConectadoBruto`:** un intervalo abierto cuenta hasta la hora del servidor.
- **Consultas sin reunión:** sin reunión, los no identificados y la línea de tiempo devuelven `[]`, mientras que el reproceso y la vinculación responden 404.
- **Estados:** el reproceso y la vinculación admiten `EnCurso` y `Finalizada`.
- **`finalizar`** (Fase 6):
  - toma el bloqueo del docente y luego el de la sesión de Zoom; si no obtiene alguno → 409 `OPERACION_CONCURRENTE`;
  - cierra en `FinRealUtc` las participaciones abiertas;
  - elimina las abiertas con entrada ≥ `FinRealUtc`, que tendrían duración cero.
- **Datos demo:** un reproceso explícito de la sesión 1 deja las 12 participaciones intactas; solo marca `ProcesadoEnUtc` en los 2 eventos del invitado no identificado.

### Cambios de datos (migración `Fase7IngestaZoom`, aditiva)
- `integracion.EventosParticipante`:
  - `+ Resultado nvarchar(20) NOT NULL DEFAULT 'Aceptado'`, con CHECK estricto (`Aceptado`, `Rechazado`);
  - `+ Anomalia nvarchar(40) NULL`, con CHECK sobre los códigos: `INGRESO_REPETIDO`, `SALIDA_SIN_ENTRADA`, `AJUSTADO_AL_INICIO`, `AJUSTADO_AL_FIN`, `EVENTO_TARDIO`, `EVENTO_FUTURO`, `FUERA_DE_HORARIO`, `ASISTENCIA_PROCESADA`;
  - `+` índice (`ReunionVirtualId`, `IdParticipanteExterno`).
- `+ integracion.VinculosParticipante`:
  - FK a `ReunionesVirtuales`, `Estudiantes` y `Usuarios`, todas NO ACTION;
  - **UNIQUE** (`ReunionVirtualId`, `IdParticipanteExterno`);
  - índice (`EstudianteId`).
- `academico.AuditoriaSesiones.Accion`:
  - se amplía de `nvarchar(20)` a `nvarchar(30)`, porque `ParticipanteVinculado` tiene 21 caracteres (ampliar no es destructivo);
  - su CHECK agrega `ParticipanteVinculado` (solo amplía el dominio de valores).
- **Datos existentes:** los 26 eventos demo quedan `Aceptado` y `Anomalia NULL`. Sus 12 participaciones no se tocan, salvo un reproceso explícito de la sesión 1.
- Configuración nueva: `Zoom:MargenEventosTardiosMinutos` (15), validada al arrancar.

### Fuera de alcance (Fase 7)
- Zoom real y webhooks firmados.
- Cálculo de asistencia, el estado `Procesada` y los ajustes (Fase 8).
- Reportes (Fase 9).
- Deshacer una vinculación manual.
- Varias reuniones por sesión.

## Fase 8 – Motor de asistencia y ajustes manuales

### Motor (función pura `MotorAsistencia`, en Application)
- **Ventana:** el horario **real** `[InicioRealUtc, FinRealUtc]`. Nunca se usa el programado. `Duración = FinReal − InicioReal` (minutos con decimales).
- **Universo:** estudiantes con **matrícula Activa** en la asignatura al procesar ∪ estudiantes con participaciones en la sesión.
- **Por estudiante:**
  1. Se recortan los intervalos a la ventana; un intervalo abierto se cierra en `FinReal`.
  2. Se unen los que se solapan o se tocan (sin duplicar minutos).
  3. `MinutosConectado` = suma, redondeada a 2 decimales.
  4. `PorcentajeConexion` = `min(100, round(minutos / duración × 100, 2))`.
  5. `PrimeraEntradaUtc` y `UltimaSalidaUtc` se toman ya recortadas; son `NULL` si el estudiante no tuvo conexión.
  6. `NumeroReconexiones` = intervalos unidos − 1 (mínimo 0).
- **Estado, en este orden:**
  1. `PorcentajeConexion < PorcentajeMinimo` → **Ausente**.
  2. `PrimeraEntrada > InicioReal + ToleranciaMinutos` → **Tarde**.
  3. Cualquier otro caso → **Presente**.
  - Las comparaciones son estrictas: llegar exactamente en el límite de tolerancia es Presente; tener exactamente el porcentaje mínimo no es Ausente.
  - **Justificado** solo se asigna por ajuste manual.
- **Parámetros:** se usan `ToleranciaMinutos` y `PorcentajeMinimo` **de la sesión**, nunca los predeterminados de la asignatura.
- **Sin conexión:** Ausente con 0 %. **Duración 0:** todos Ausente con 0 %, explicación `SESION_SIN_DURACION`.
- **Explicación** (en el DTO, derivada de los valores guardados): `{ codigo, texto }`, con `codigo` ∈ `SIN_CONEXION`, `PORCENTAJE_INSUFICIENTE`, `LLEGADA_TARDIA`, `CUMPLE`, `SESION_SIN_DURACION`, `AJUSTE_MANUAL`.
  - El texto da las cifras, por ejemplo "Conexión del 68,00 % (mínimo 75 %)" o "Llegó 12,5 min después del inicio (tolerancia 10 min)".
  - Si la fila tiene un ajuste manual, se informan el estado ajustado y también el cálculo automático.

### Reglas de proceso
- **Procesar** (`Finalizada → Procesada`, solo manual):
  - Exige `ahora ≥ FinReal + Zoom:MargenEventosTardiosMinutos` (15); si no → 422 `MARGEN_EVENTOS_PENDIENTE`, informando a partir de cuándo se puede.
  - **Sesión corta** (duración real < `Asistencia:DuracionMinimaMinutos`, 5): exige `confirmarSesionCorta: true` y el rol **Administrador**.
    - Un Docente → 422 `SESION_CORTA_REQUIERE_ADMINISTRADOR`.
    - El Administrador sin la confirmación → 422 `SESION_CORTA_REQUIERE_CONFIRMACION`.
    - Nunca se cambia al horario programado.
  - Otro estado → 409 `TRANSICION_NO_PERMITIDA` con `estadoActual`. Repetir el proceso → 409.
- **Vista previa:** calcula **sin escribir nada**.
  - Admite sesiones `Finalizada` (también dentro del margen, con `advertencias: ["MARGEN_EVENTOS_PENDIENTE"]`) y `Procesada` (muestra lo que haría un recálculo, sin tocar los ajustes manuales).
  - Otro estado → 422 `SESION_NO_FINALIZADA`.
- **Recalcular:** solo en `Procesada`.
  - Recalcula todas las filas del universo:
    - inserta las nuevas;
    - en las automáticas, actualiza el estado y las métricas si cambian;
    - en las **manuales**, conserva estado y `EsAjusteManual` y actualiza solo las métricas;
    - las filas de estudiantes que ya no están en el universo se conservan sin cambios.
  - Respuesta: `{ totales, nuevas, actualizadas, sinCambios, manualesConservadas, cambiosDeEstado: [{ estudianteId, anterior, nuevo }] }`.
  - **Idempotente:** un segundo recálculo da 0 cambios. `CalculadoEnUtc` solo cambia en las filas modificadas.
- **Ajuste manual** (solo en `Procesada`):
  - `{ estado: Presente|Tarde|Ausente|Justificado, motivo (1–500, obligatorio) }`;
  - el mismo estado que el actual → 422 `ESTADO_SIN_CAMBIO`;
  - en una transacción: `Estado`, `EsAjusteManual = 1` y una fila en `AjustesAsistencia` (anterior, nuevo, motivo, usuario y fecha UTC);
  - se permiten ajustes sucesivos, todos auditados.
- **Concurrencia:** procesar, recalcular y ajustar toman `sp_getapplock` `AulaCheck:Zoom:Sesion:{id}`, el mismo bloqueo de la ingesta, con espera de 10 s → si se agota, 409 `OPERACION_CONCURRENTE`.
  - La transición es atómica: `UPDATE … WHERE Estado = 'Finalizada'`.
  - Las filas, la transición y la auditoría van en una sola transacción.
- **Auditoría de sesión:** `AuditoriaSesiones` agrega las acciones `AsistenciaProcesada` y `AsistenciaRecalculada`. El `Detalle` lleva los totales, `confirmarSesionCorta` y los cambios de estado (solo Id), sin datos personales.
- **Eventos posteriores al proceso:** la Fase 7 ya los rechaza (`ASISTENCIA_PROCESADA`). El recálculo usa las participaciones vigentes; no reabre la ingesta (P-11).

### DTO
- `AsistenciaDto = { estudianteId, numeroCuenta, nombreCompleto, estado, primeraEntradaUtc|null, ultimaSalidaUtc|null, minutosConectado, porcentajeConexion, numeroReconexiones, esAjusteManual, calculadoEnUtc, explicacion: { codigo, texto } }`
- `ResumenAsistenciaDto = { sesionId, estadoSesion, duracionRealMinutos, toleranciaMinutos, porcentajeMinimo, total, presentes, tardes, ausentes, justificados, porcentajeAsistencia, porcentajeAsistenciaConJustificados }`
  - `porcentajeAsistencia = (presentes + tardes) / total × 100`;
  - `porcentajeAsistenciaConJustificados = (presentes + tardes + justificados) / total × 100`;
  - con total 0, ambos son 0.
- `AjusteAsistenciaDto = { id, estadoAnterior, estadoNuevo, motivo, usuario: { id, nombreCompleto, rol }, fechaUtc }`
- `MiAsistenciaDto` (Estudiante) = `{ sesionId, asignatura: { id, codigo, nombre }, titulo, inicioRealUtc, estado, porcentajeConexion, minutosConectado, esAjusteManual, explicacion }`. **No** incluye el motivo de los ajustes.

### Endpoints
| Método y ruta | Roles | Respuestas |
|---|---|---|
| `GET /api/sesiones/{id}/asistencia/vista-previa` | Administrador · Docente (dueño) | 200 `{ resumen, filas: [AsistenciaDto], advertencias }` · 404 · 422 |
| `POST /api/sesiones/{id}/asistencia/procesar` | Administrador · Docente (dueño) | 200 `{ resumen, filas }` · 400 · 404 · 409 · 422 |
| `POST /api/sesiones/{id}/asistencia/recalcular` | Administrador · Docente (dueño) | 200 resultado del recálculo · 404 · 409 · 422 (`SESION_NO_PROCESADA`) |
| `GET /api/sesiones/{id}/asistencia` | Administrador · Docente (dueño) | 200 `[AsistenciaDto]` (orden por `NumeroCuenta`) · 404 · 422 (`SESION_NO_PROCESADA`) |
| `GET /api/sesiones/{id}/asistencia/resumen` | Administrador · Docente (dueño) | 200 `ResumenAsistenciaDto` · 404 · 422 |
| `PATCH /api/sesiones/{id}/asistencia/{estudianteId}` | Administrador · Docente (dueño) | 200 `AsistenciaDto` · 400 · 404 · 409 · 422 |
| `GET /api/sesiones/{id}/asistencia/{estudianteId}/ajustes` | Administrador · Docente (dueño) | 200 `[AjusteAsistenciaDto]` (cronológico) · 404 |
| `GET /api/estudiantes/me/asistencias` | **Estudiante** | 200 paginado `MiAsistenciaDto`, solo sesiones `Procesada` y solo las propias. Filtro `?asignaturaId=` |

- **Cuerpos:** `procesar` acepta `{ confirmarSesionCorta?: bool }` o un cuerpo vacío. `PATCH`: `{ estado, motivo }`.
- **Accesos:**
  - el Estudiante recibe 403 en todos los endpoints salvo `me/asistencias`; Administrador y Docente reciben 403 en `me/asistencias`;
  - un Docente sobre una sesión ajena → 404;
  - anónimo → 401.
- **Orden de comprobación:** 401/403 → 400 → 404 → 409 (estado de la sesión) → 422 → 409 (concurrencia).
- **Logs:** sin nombres, correos ni motivos; solo Id y códigos.

### Cambios de datos (migración `Fase8AuditoriaAsistencia`, aditiva)
- El CHECK de `AuditoriaSesiones.Accion` agrega `AsistenciaProcesada` y `AsistenciaRecalculada` (caben en nvarchar(30)).
- `Asistencias` y `AjustesAsistencia` se reutilizan sin cambios. `Observacion` no se usa: la explicación se deriva de los valores guardados.
- Configuración nueva: `Asistencia:DuracionMinimaMinutos` (5), validada al arrancar.

### Fuera de alcance (Fase 8)
- Revertir un ajuste manual al cálculo automático (P-13).
- Reabrir la ingesta después del proceso (P-11).
- Vincular participantes con la sesión ya `Procesada` (P-14).
- Reportes y CSV (Fase 9).

## Fase 9 – Reportes, historial y exportación CSV

> Solo lectura. Los reportes se calculan a partir de `academico.Asistencias` de sesiones **`Procesada`**. Las sesiones sin procesar no cuentan. No hay migraciones.

### Reglas
- **Base de cálculo:** las filas de `Asistencias` de las sesiones `Procesada` de la asignatura dentro del rango `?desde=&?hasta=` (instantes UTC, sobre `InicioRealUtc`, `desde ≤ inicio < hasta`).
  - Sin rango, se toman todas.
  - Rango máximo: 366 días (400 si se supera); `desde > hasta` → 400.
- **Indicadores por estudiante:**
  - `sesiones` (filas), `presentes`, `tardes`, `ausentes` y `justificados`;
  - `porcentajeAsistencia = (presentes + tardes) / sesiones × 100`;
  - `porcentajeAsistenciaConJustificados = (presentes + tardes + justificados) / sesiones × 100`;
  - `promedioConexion` = media de `PorcentajeConexion`;
  - `minutosConectados` = suma.
  - Todas las cifras con 2 decimales fijos, como en la Fase 8. Con 0 sesiones, los porcentajes son 0.
- **Riesgo:** `enRiesgo = sesiones > 0 && porcentajeAsistencia < Reportes:UmbralRiesgoPorcentaje` (80 por defecto, validado al arrancar). Es un indicador informativo para el dashboard.
- **Estudiantes incluidos:** los que tienen al menos una fila en el rango, aunque hoy tengan la matrícula retirada (el historial no se pierde). Se indica `matriculaActiva`.
- **Orden:** `NumeroCuenta` para los estudiantes; `InicioRealUtc` para las sesiones.

### CSV
- **Formato:** RFC 4180, UTF-8 **con BOM** (para Excel), separador `,`, punto decimal, fin de línea CRLF y la primera fila con encabezados en español.
  - Los textos se escapan siempre: un valor con `,`, `"` o un salto de línea va entre comillas, con las comillas duplicadas.
- **Protección contra la inyección de fórmulas:** si un texto empieza por `=`, `+`, `-`, `@`, tabulador o retorno de carro, se le antepone `'`.
- **Respuesta:** `Content-Type: text/csv; charset=utf-8` y `Content-Disposition: attachment; filename="..."`, con un nombre ASCII sin datos personales, por ejemplo `asistencia-sesion-{id}-{yyyyMMdd}.csv` o `asistencia-asignatura-{id}.csv`.
- **Límite:** 10 000 filas; si se supera → 422 `LIMITE_EXPORTACION` (hay que acotar el rango).
- **Fechas:** UTC en ISO 8601 (`2026-11-09T14:00:00Z`).
- **Logs:** se registra quién exportó qué (Id de usuario, recurso y cantidad de filas), sin el contenido.

### Endpoints
| Método y ruta | Roles | Respuesta |
|---|---|---|
| `GET /api/asignaturas/{id}/reportes/asistencia` | Administrador · Docente (dueño) | 200 `ReporteAsignaturaDto` · 400 · 404 |
| `GET /api/asignaturas/{id}/reportes/asistencia.csv` | Administrador · Docente (dueño) | 200 CSV (una fila por estudiante) · 400 · 404 · 422 |
| `GET /api/sesiones/{id}/asistencia.csv` | Administrador · Docente (dueño) | 200 CSV (una fila por estudiante, con la explicación) · 404 · 422 `SESION_NO_PROCESADA` |
| `GET /api/estudiantes/{id}/historial-asistencia` | Administrador · Docente (solo las sesiones de **sus** asignaturas; si el estudiante no tiene filas en ellas → 404) | 200 `HistorialEstudianteDto` · 400 · 404 |
| `GET /api/estudiantes/{id}/historial-asistencia.csv` | Igual que el anterior | 200 CSV · 400 · 404 · 422 |
| `GET /api/estudiantes/me/resumen-asistencia` | **Estudiante** | 200 `[ResumenAsignaturaEstudianteDto]` (sus asignaturas, con indicadores) |

- **Filtros:** `?desde=&hasta=` en todos; `?asignaturaId=` en el historial.
- **Accesos:**
  - el Estudiante recibe 403 en todos menos `me/resumen-asistencia` (y su `me/asistencias` de la Fase 8);
  - un Docente sobre una asignatura o sesión ajena → 404;
  - anónimo → 401.
- **DTO:**
  - `ReporteAsignaturaDto = { asignatura: { id, codigo, nombre, seccion, periodo }, desde|null, hasta|null, umbralRiesgo, sesiones: [{ sesionId, titulo, inicioRealUtc, total, presentes, tardes, ausentes, justificados, porcentajeAsistencia }], estudiantes: [IndicadoresEstudianteDto], totales: { sesiones, registros, presentes, tardes, ausentes, justificados, porcentajeAsistencia, estudiantesEnRiesgo } }`
  - `IndicadoresEstudianteDto = { estudianteId, numeroCuenta, nombreCompleto, matriculaActiva, sesiones, presentes, tardes, ausentes, justificados, porcentajeAsistencia, porcentajeAsistenciaConJustificados, promedioConexion, minutosConectados, enRiesgo }`
  - `HistorialEstudianteDto = { estudiante: { id, numeroCuenta, nombreCompleto }, porAsignatura: [{ asignatura, indicadores }], registros: [{ sesionId, asignaturaId, titulo, inicioRealUtc, estado, porcentajeConexion, minutosConectado, esAjusteManual, explicacion }] }`
  - `ResumenAsignaturaEstudianteDto = { asignatura: { id, codigo, nombre }, sesiones, presentes, tardes, ausentes, justificados, porcentajeAsistencia, porcentajeAsistenciaConJustificados, enRiesgo }`
- **Contenido de los CSV:**
  - **Asignatura:** `NumeroCuenta, NombreCompleto, MatriculaActiva, Sesiones, Presentes, Tardes, Ausentes, Justificados, PorcentajeAsistencia, PorcentajeConJustificados, PromedioConexion, MinutosConectados, EnRiesgo`.
  - **Sesión:** `NumeroCuenta, NombreCompleto, Estado, PrimeraEntradaUtc, UltimaSalidaUtc, MinutosConectado, PorcentajeConexion, Reconexiones, AjusteManual, Explicacion`.
  - **Historial:** `Asignatura, Sesion, InicioRealUtc, Estado, PorcentajeConexion, MinutosConectado, AjusteManual, Explicacion`.
  - Los CSV **no** incluyen correos ni los motivos de los ajustes.

### Precisiones de la Fase 9 (revisadas después de la implementación)
- **Rango:** el máximo de 366 días se aplica solo cuando llegan `desde` y `hasta`. Con un solo límite no hay tope (el CSV sigue limitado a 10 000 filas).
- **Riesgo:** se compara el porcentaje ya redondeado, de forma estricta; 80,00 % **no** está en riesgo.
- **Historial:**
  - un Docente recibe 404 si el estudiante no existe o no tiene filas en sus asignaturas (también con un `asignaturaId` ajeno); el Administrador recibe 200 vacío si no hay filas;
  - `porAsignatura[].indicadores` agrega `matriculaActiva`.
- **`me/resumen-asistencia`:** las asignaturas con matrícula Activa (aunque tengan 0 sesiones) más las que tengan filas; orden por código. Sin ficha de estudiante → `[]`.
- **CSV:** los textos van siempre entre comillas; los números sin comillas, con 2 decimales en los `decimal`; los booleanos `true`/`false`; los nulos como campo vacío. En el historial, `Asignatura` es el código y `Sesion` el título.
- **Encabezados de los CSV:** las listas de columnas de este contrato se muestran sin comillas por legibilidad; en el archivo, los encabezados (como todos los textos) van **entre comillas** (RFC 4180). Verificado en la QA de la Fase 13.
- **Nombres de archivo:** `asistencia-asignatura-{id}.csv`, `asistencia-sesion-{id}-{yyyyMMdd}.csv` (fecha del inicio real) e `historial-asistencia-estudiante-{id}.csv`.

### Fuera de alcance (Fase 9)
- PDF y gráficos: el dashboard es de la Fase 11.
- Reportes programados o por correo.
- Reportes de varias asignaturas a la vez para el Administrador (P-15).

### Secretos
- `Jwt:SigningKey` **no** se guarda en archivos versionados.
- En desarrollo vive en `backend/src/AulaCheck.Api/appsettings.Development.local.json` (ignorado por Git), que genera `scripts/new-jwt-key.ps1`.
- La API **no arranca** si falta la clave o si mide menos de 32 bytes.
- No se usan user-secrets ni variables de entorno globales: ambos viven fuera del proyecto (política de aislamiento).
- **Logs:** nunca se registran contraseñas, tokens, hashes ni la cabecera `Authorization`. Los intentos fallidos se registran con el correo enmascarado (`do***@demo.aulacheck.test`).
