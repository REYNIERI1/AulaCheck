# Reuniones reales con Jitsi (JaaS) – entorno de pruebas

Prueba de la integración real: el docente crea una reunión de Jitsi desde AulaCheck, los estudiantes entran con sus
cuentas y la asistencia se calcula con los eventos reales (entradas y salidas) que Jitsi envía por webhook.
**Canvas y Zoom siguen simulados** y sus simuladores no cambian: la reunión simulada y la real conviven (una sesión
usa una u otra).

## Piezas
| Pieza | Dónde |
|---|---|
| API de pruebas (entorno `Jitsi`, base `AulaCheckJitsi`) | `127.0.0.1:5280` → `https://aulacheck-test.example.com` (túnel `aulacheck-jitsi`) |
| APK de pruebas | `dist\AulaCheck-UTH-jitsi.apk` (id `com.aulacheck.aulacheck.jitsi`, nombre «AulaCheck Jitsi»; se instala junto a la de feria) |
| Webhook de JaaS | `https://aulacheck-test.example.com/api/webhooks/jaas` (firma HMAC `X-Jaas-Signature` + cabecera `Authorization`) |
| Secretos | `backend\src\AulaCheck.Api\appsettings.Jitsi.local.json` y `poc\jitsi\secretos\` (ignorados por Git); nada en Flutter |

La API de feria (5260) y su túnel no se tocan. La base `AulaCheckJitsi` es una copia de `AulaCheckFeria` (respaldo en
`.tools\backups\`).

## Endpoints nuevos
- `POST /api/sesiones/{id}/reunion/jitsi` – crea la reunión real (Administrador o docente de la asignatura).
- `POST /api/sesiones/{id}/reunion/jitsi/unirse` – enlace con JWT: docente (moderador) o estudiante matriculado con la sesión En curso.
- `GET /api/estudiantes/me/sesiones-en-curso` – clases En curso del estudiante con reunión real.
- `POST /api/webhooks/jaas` – eventos `PARTICIPANT_JOINED` / `PARTICIPANT_LEFT` (idempotente; solo con firma válida).

## Encender y apagar
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\jitsi-iniciar.ps1   # API 5280 + túnel (sin canalizar la salida)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\jitsi-detener.ps1    # apaga solo lo del entorno Jitsi
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\jitsi-prueba-api.ps1 # prueba de humo (roles, estados, webhook)
```

## Prueba con celulares
1. Instala `AulaCheck-UTH-jitsi.apk` en 2 o 3 celulares y la app **Jitsi Meet** (Play Store).
2. Docente (`docente01@demo.aulacheck.test`, contraseña en `.tools\feria-credenciales.txt`): asignatura **Bases de Datos I (DEMO-BD1)** →
   Sesiones → **+** (crea una sesión) → ábrela → **Crear reunión real (Jitsi)** → **Iniciar** → **Unirme como moderador**.
3. Estudiante (`estudiante01@demo.aulacheck.test`, matriculado en DEMO-BD1): en **Inicio** aparece **Clase en curso** →
   **Unirme a la reunión**.
4. Docente: en la sesión, las pestañas **Participaciones** se actualizan solas con las entradas y salidas reales.
   Prueba salir y volver a entrar (reconexión).
5. Docente: **Finalizar** → **Vista previa de asistencia** (estados y porcentajes) → **Procesar asistencia** → **Ver asistencia**
   y **Reportes**. El estudiante ve su resultado en **Mi asistencia**.

## Limitaciones
- Cada estudiante se identifica por el **correo institucional** del JWT; si no coincide, queda «no identificado» y el docente lo vincula a mano.
- Los webhooks tardan unos segundos; un evento de salida perdido hace que el motor cierre la conexión al fin de la clase.
- El plan Dev de JaaS es gratuito hasta 25 usuarios activos al mes. El equipo debe estar encendido y con internet.
- Datos personales (nombre y correo) pasan por JaaS (8x8): usar solo cuentas demo.
