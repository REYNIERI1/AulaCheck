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

### Secretos
- `Jwt:SigningKey` **no** se guarda en archivos versionados.
- En desarrollo vive en `backend/src/AulaCheck.Api/appsettings.Development.local.json` (ignorado por Git), que genera `scripts/new-jwt-key.ps1`.
- La API **no arranca** si falta la clave o si mide menos de 32 bytes.
- No se usan user-secrets ni variables de entorno globales: ambos viven fuera del proyecto (política de aislamiento).
- **Logs:** nunca se registran contraseñas, tokens, hashes ni la cabecera `Authorization`. Los intentos fallidos se registran con el correo enmascarado (`do***@demo.aulacheck.test`).
