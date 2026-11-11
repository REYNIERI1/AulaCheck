# Fase 3 – Autenticación JWT y control de acceso por roles (informe técnico)

**Fecha:** 11-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) · **QA:** [docs/qa/fase-3-resultados.md](../qa/fase-3-resultados.md) · **Guía Flutter:** [docs/integracion/flutter-autenticacion.md](../integracion/flutter-autenticacion.md)

## Funcionalidades
- **Login con correo y contraseña** (`POST /api/auth/login`), que verifica el hash PBKDF2 de la Fase 2.
- **JWT HS256** con emisor `AulaCheck.Api`, audiencia `AulaCheck.Clients`, vigencia de 60 min y tolerancia de reloj de 30 s.
  - Valida firma, emisor, audiencia y vigencia, y acepta solo el algoritmo HS256.
  - Claims: `sub`, `email`, `name`, `role`, `jti`, `iat`, `docente_id` y `estudiante_id`.
- **Roles:** Administrador (nuevo), Docente y Estudiante. La autorización usa `[Authorize(Roles)]`. La política de reserva exige token en todas las acciones de controlador no anónimas.
- **Perfil** (`GET /api/auth/me`) y 3 endpoints de verificación de permisos, todos de solo lectura.
- **Protección contra intentos repetidos:**
  - Límite por IP de 10 intentos por minuto (429 + `Retry-After`).
  - Bloqueo persistente de la cuenta tras 5 fallos consecutivos, durante 15 min.
  - Costo equivalente para correos inexistentes, mediante un hash ficticio.
- **Errores:** ProblemDetails en 400, 401, 403, 404, 405, 415, 429 y 500. Los 401 incluyen `WWW-Authenticate: Bearer`. Los mensajes son genéricos y no revelan si un correo existe.
- **Secretos y logs:**
  - La clave JWT es local, de 512 bits, y queda fuera de Git (`scripts/new-jwt-key.ps1`).
  - La API no arranca si falta la clave o mide menos de 32 bytes, y el mensaje de error no la muestra.
  - Los logs nunca contienen contraseñas, tokens, hashes ni la cabecera Authorization. Los correos van enmascarados.
  - Los records de petición y respuesta ocultan los secretos en `ToString()`.
- **Swagger:** esquema Bearer con el botón **Authorize**, exigido solo en las operaciones protegidas.
- **Flutter:** guía de consumo con URL base, HTTP solo para el build de debug, almacenamiento seguro, interceptor de Dio y manejo de 401/403/429.

## Base de datos
- **Migración `20261111070942_Fase3SeguridadYRoles`**, aplicada con `scripts/db-update.ps1` después de verificar el destino (`.` / `AulaCheckDB` / Windows):
  - Agrega 2 columnas a `seguridad.Usuarios` (`IntentosFallidosConsecutivos` con default 0 y `BloqueadoHastaUtc`).
  - Agrega un CHECK nuevo y recrea los 9 CHECK de estados en versión estricta.
  - No contiene DROP de tablas o columnas, UPDATE ni DELETE en el `Up`.
- **Datos:** se agregó solo el administrador demo `admin@demo.aulacheck.test`. La huella (checksum por tabla) de los datos existentes es **idéntica** antes y después.
- **Recuperación:** sigue en FULL.

## Defectos
| Id | Descripción | Estado |
|---|---|---|
| D-01 | EF desvinculaba en silencio al primer estudiante o docente si dos compartían usuario en el mismo contexto | **Corregido.** La relación pasó a N:1 con índice único (error 2601) y el dominio valida el rol. 10 pruebas de regresión |
| D-02 | Los CHECK de estados aceptaban variantes en mayúsculas o con espacios finales | **Corregido.** CHECK binarios y sin espacios, sin alterar datos. 21 pruebas de regresión |
| D-03 | La contraseña aparecía en los logs con MVC en nivel Trace (por el `ToString` del record) | **Corregido.** `PrintMembers` oculta los secretos. Hay pruebas de regresión con logs en Trace |
| D-04 | Un cliente anónimo recibía 401 en lugar de 405/415 | **Corregido.** La política de reserva solo aplica a acciones. 13 pruebas de regresión |

## Agentes
| Agente | Trabajo |
|---|---|
| Arquitecto | Contrato de autenticación y sus precisiones; líneas base (global, SQL y huella de datos); clave JWT local; revisión del código y de la migración; aplicación verificada de la migración; asignación de correcciones; verificación en vivo (45 comprobaciones) e integridad; commit |
| backend-dev | Dominio (rol Administrador, bloqueo, validación de rol de D-01); AuthService, JwtTokenService, repositorios, controladores, RBAC, rate limiting, ProblemDetails y OpenAPI Bearer; corrección de D-03 y D-04 |
| sql-specialist | Configuración N:1 (D-01), columnas de bloqueo, CHECK estrictos (D-02), migración, script SQL 0002, administrador demo idempotente y corrección del script de verificación (QUOTED_IDENTIFIER) |
| integration-specialist | `docs/integracion/flutter-autenticacion.md` y 16 observaciones al contrato, incorporadas como "Precisiones" |
| qa-tester | 289 pruebas nuevas o actualizadas: unitarias, de integración con fakes, E2E contra AulaCheckDB con usuarios temporales eliminados al terminar, de seguridad y de regresión. Detectó D-03 y D-04 |

## Pruebas
- **Suite completa:** 502/502 aprobadas (185 unitarias, 179 de integración y 138 de base de datos). Compilación Release con 0 advertencias.
- **Verificación en vivo del coordinador** (API en el puerto 5250):
  - Login de los 3 roles.
  - Correo inexistente → 401 genérico; cuerpo inválido → 400.
  - Matriz de permisos completa (16 casos) y `/api/usuarios` sin passwordHash.
  - Tokens rechazados con 401: rol manipulado, firma alterada, `alg:none`, expirado, otro emisor y otra audiencia.
  - 405 por D-04 y 429 con `Retry-After` en el límite de intentos.
  - Logs sin contraseña, tokens, clave ni correos completos.
- Una comprobación del script de verificación del coordinador se marcó en falso como "falla": PowerShell 5.1 leyó mal el carácter "á" del texto esperado. La respuesta real de la API era la correcta ("Credenciales inválidas.").

## Aislamiento
- `PRUEBAS` sigue intacta: mismos objetos, fechas de modificación, 6 filas y archivos.
- Las bases, logins, configuración y servicios de SQL Server no cambiaron.
- El estado global del equipo no cambió en ninguna de las 13 comprobaciones (`scripts/global-snapshot.ps1`): PATH, variables, certificados, SDK del sistema, Git, NuGet, Flutter, emulador, reservas de URL, etc.
  - Esta huella no ejecuta el dotnet del sistema, para no dejar rastros.
- No quedan procesos de AulaCheck en ejecución.
- **Incidencia menor:** backend-dev creó y luego borró un archivo vacío `/tmp/x`, fuera del proyecto. No quedó rastro.

## Pendientes y observaciones
- No hay refresh token ni revocación: el cierre de sesión es local y un token vale hasta su `exp`. Queda para una fase futura.
- Un usuario desactivado con un token vigente solo se rechaza en `/me`. Se revisará cuando existan operaciones de escritura.
- El bloqueo por cuenta permite inferir qué correos existen (comportamiento previsto en el contrato). Si se pone un proxy inverso delante, habrá que configurar ForwardedHeaders para el límite por IP.
- Las pruebas con rollback consumen valores IDENTITY (habrá huecos en los Ids, sin efecto en los datos).
