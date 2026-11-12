# ADR 0003 – Validación de sesión, revocación de tokens y riesgo de enumeración

**Fecha:** 12-nov-2026 · **Estado:** aceptada (revocación) / **propuesta pendiente de autorización** (mitigación de enumeración)

## 1. Validación de sesión y revocación (implementado)
**Problema:**
- Un JWT es válido hasta su `exp`.
- Hasta la Fase 3, un usuario desactivado podía seguir usando su token en todos los endpoints menos `/me`.
- Cerrar la sesión era solo local.

**Decisión:** validar en cada petición autenticada, en `JwtBearerEvents.OnTokenValidated`, contra la base de datos:
1. **El usuario existe y está activo:** sin caché; tiene efecto inmediato.
2. **Sello de seguridad (`sst`):** un GUID por usuario (`Usuarios.SelloSeguridad`) que viaja en el token. `logout-all` lo rota, y todos los tokens anteriores dejan de servir con una sola actualización atómica, sin guardar cada token emitido.
3. **Lista de revocados por `jti`** (`seguridad.TokensRevocados`): `logout` revoca solo el token actual. Se guarda hasta su `exp`, y los vencidos (`exp < ahora − ClockSkew`) se purgan del mismo usuario en cada revocación.

**Por qué persiste:** la revocación vive en la base, no en memoria. Se verificó con un reinicio **real** del proceso de la API: el token revocado siguió dando 401 y otro token del mismo usuario siguió dando 200.

**Costo:** hasta 2 consultas indexadas por petición protegida (el usuario por su PK y un `EXISTS` sobre `UX_TokensRevocados_Jti`). Los endpoints anónimos y las rutas inexistentes (404) no consultan la base.

**Fallo de la base:** responde 500, nunca 401, para que el cliente móvil no cierre la sesión por un error temporal.

**Concurrencia:**
- La revocación es un `INSERT … WHERE NOT EXISTS` con `UPDLOCK, HOLDLOCK`, idempotente y sin excepciones (D-05).
- `logout-all` es un `UPDATE` atómico (gana la última rotación).

**Alternativas descartadas:**
- **Caché en memoria del estado:** podría dejar pasar un token revocado o un usuario desactivado durante el tiempo de la caché, y no se comparte entre instancias.
- **Tokens de vida muy corta con refresh token:** amplía el alcance y el contrato. Queda para una fase futura.

## 2. Riesgo de enumeración de cuentas (análisis y propuesta; NO implementado)
**Riesgo:**
- El bloqueo por cuenta (5 fallos → 429 con `Retry-After`) solo ocurre si el correo existe. Con un correo inexistente la respuesta siempre es 401.
- Así, un atacante puede inferir qué correos están registrados enviando 6 intentos.
- El tiempo de respuesta ya está igualado (hash ficticio), pero el código HTTP no.
- El límite de 10 intentos por minuto por IP solo lo hace más lento, y se puede rodear rotando IPs.
- **Riesgo relacionado (denegación de servicio):** cualquiera puede bloquear durante 15 min la cuenta de otra persona.

**Mitigaciones propuestas, compatibles con el contrato actual** (ninguna cambia rutas, códigos ni cuerpos):
1. **Bloqueo simétrico:** llevar también un contador de fallos para los correos **inexistentes**, por el hash del correo normalizado, en memoria con expiración o en una tabla pequeña. Al llegar a 5 fallos, responder el mismo 429 con el mismo `Retry-After`. Así 401 y 429 aparecen igual para cualquier correo.
2. **Límite adicional por correo:** una segunda partición del rate limiter por el hash del correo, con el mismo umbral exista o no la cuenta. También frena los ataques que rotan IPs.

Una alternativa más fuerte sería responder 401 también durante el bloqueo, pero cambia el contrato y la experiencia de uso. No se recomienda sin decisión del usuario.

**Estado:** pendiente de autorización del usuario. No se implementó por la instrucción de no ampliar el alcance.
