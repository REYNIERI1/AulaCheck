# POC Jitsi (JaaS) – laboratorio aislado

Objetivo: comprobar si AulaCheck puede registrar asistencia a partir de una videoconferencia **real** (sin simulador).
Todo es ficticio (docente y 3 estudiantes de ejemplo). Nada de esto toca la API de feria (5260), su túnel, la APK ni ninguna base de datos.

## Qué hay
| Archivo | Para qué |
|---|---|
| `Receptor/` | Mini API en `127.0.0.1:5270`: emite los JWT, recibe los webhooks de JaaS (solo si la firma es válida) y calcula la asistencia con `MotorAsistencia` |
| `configurar.ps1` | Guarda tus credenciales de JaaS en archivos locales ignorados por Git (se ejecuta en tu terminal) |
| `iniciar.ps1` / `detener.ps1` | Encienden y apagan el receptor y un túnel rápido de Cloudflare (URL temporal, sin DNS) |
| `prueba-tecnica.ps1` | Verifica el receptor con eventos sintéticos **antes** de usar JaaS (no es la demostración) |

## Seguridad del receptor
- Por internet solo se acepta `POST /webhooks/jaas`. Todo lo demás responde 404 si llega por el túnel.
- Se exige la firma `X-Jaas-Signature` (HMAC-SHA256 con el secreto del endpoint, marca de tiempo ≤ 10 min) **y** la cabecera `Authorization`. Sin ambas: 401.
- Duplicados descartados por `idempotencyKey`. Credenciales y claves: `config.local.json` y `secretos/` (ignorados por Git).

## Paso a paso (tú)
**Antes de empezar:** si en cualquier paso piden tarjeta de crédito, un plan de pago o dicen que los webhooks no están incluidos en el plan gratuito, **detente y avísame**. No contrates nada.

1. **Cuenta.** Entra a https://jaas.8x8.vc y elige *Sign up for free* (plan Developer: 25 usuarios activos/mes gratis). Usa un correo tuyo.
2. **AppID.** En la consola (*Developer Console*) copia el **AppID** (empieza con `vpaas-magic-cookie-`).
3. **Clave de API.** *API Keys* → *Add API key* → *Generate API key*. Descarga el archivo de la **clave privada** (solo se descarga una vez; guárdalo en una carpeta tuya, por ejemplo Descargas) y copia el **Key ID** (`vpaas-magic-cookie-…/xxxxxx`).
4. **Credenciales locales.** En una terminal PowerShell, en `C:\Proyectos\AulaCheck`:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File poc\jitsi\configurar.ps1
   ```
   Te pide AppID, Key ID, ruta del archivo de la clave privada y (oculto) el *signing secret* del webhook. Si aún no tienes el secreto, déjalo para el paso 6 y vuelve a ejecutar el script. Al terminar muestra un valor `Bearer …`: cópialo.
5. **Encender el laboratorio:**
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File poc\jitsi\iniciar.ps1
   ```
   Imprime `URL del webhook para el panel de JaaS: https://….trycloudflare.com/webhooks/jaas`.
6. **Webhook en JaaS.** *Webhooks* → *Add endpoint*: pega esa URL, en *Authorization* pega el valor `Bearer …` del paso 4 y marca los eventos `PARTICIPANT_JOINED` y `PARTICIPANT_LEFT` (opcionalmente también los de sala). Usa *Reveal secret* para ver el *signing secret* (`whsec_…`) y entrégalo a `configurar.ps1` (paso 4). Después de actualizar la configuración, apaga y vuelve a encender (`detener.ps1` → `iniciar.ps1`); **la URL del túnel rápido cambia cada vez**, así que actualiza también la URL del webhook en JaaS.
7. **Prueba con celulares.** Abre http://127.0.0.1:5270/ en tu PC → *Crear sala* → *Iniciar clase*. Entra tú como **docente** desde el navegador del PC (enlace del docente) y abre los enlaces de **Ana** y **Beto** en dos celulares (copia el enlace o escanea el QR; instala la app *Jitsi Meet* si el celular lo pide). Deja a **Carla** sin entrar para comprobar la ausencia.
8. **Escenario sugerido (≈10 min):** Ana entra y se queda; Beto entra, sale a mitad y vuelve (reconexión); Carla nunca entra. Pulsa *Finalizar clase* y revisa estados, porcentajes y la línea de tiempo.
9. **Apagar:** `poc\jitsi\detener.ps1`.

## Limitaciones conocidas
- Pendiente de confirmar en vivo: que el plan gratuito incluya webhooks, la resolución del `timestamp` y si cada reconexión trae un `participantId` nuevo.
- Los eventos pueden llegar desordenados o duplicados: el receptor los ordena por `timestamp` y descarta duplicados.
- Si falta un evento de salida, el motor cierra la conexión al fin de la clase (puede sobrestimar).
