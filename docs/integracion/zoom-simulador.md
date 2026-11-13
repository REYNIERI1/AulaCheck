# Simulador de Zoom (`ZoomSimulator`)

> **No existe ninguna conexión real con Zoom.** AulaCheck no llama a la API de Zoom, no recibe webhooks de Zoom y no tiene credenciales de Zoom. Todos los eventos de participantes provienen de `SimulatedZoomProvider` (escenarios JSON ficticios o un generador aleatorio) o de la ingesta genérica del Administrador. Se marcan con `Proveedor = "ZoomSimulator"` y la app debe mostrarlos con el distintivo "Datos simulados".

Fuente de verdad: [`docs/contrato-api.md`](../contrato-api.md), sección "Fase 7". Formato y resultados esperados de los escenarios: [`simulators/data/zoom/README.md`](../../simulators/data/zoom/README.md).

## 1. Piezas

| Pieza | Proyecto | Papel |
|---|---|---|
| `IMeetingEventSource` y sus records (`ContextoReunion`, `EventoReunionExterno`...) | Application (puerto neutral) | Lo único que conoce el motor de ingesta. |
| `SimulatedZoomProvider` | Integrations (`Zoom/`) | Implementación simulada: lee los escenarios, sustituye marcadores, convierte desfases en instantes y genera eventos aleatorios. |
| `ZoomSimulatorOptions` (`Integrations:Zoom:RutaDatos`) | Integrations | Carpeta de datos; por defecto `simulators/data/zoom`. |
| `ZoomSimulatorStartupCheck` | Integrations | Al arrancar, advierte si falta la carpeta de escenarios. **No bloquea** la API. |
| Motor de ingesta (servicio de Application) | Application | Aplica idempotencia, ventana, emparejamiento e intervalos (reglas 1–12 del contrato). |

El simulador **no aplica reglas de ingesta**: entrega los eventos tal cual (incluidos duplicados, desorden, salidas sin entrada o eventos fuera de horario) y el motor decide.

```
escenario JSON tipo Zoom ──► SimulatedZoomProvider ──► LoteEventosReunion (neutral) ──► motor de ingesta ──► EventosParticipante / Participaciones
                                 ▲
             ContextoReunion (IdReunionExterna, InicioReal, FinEfectivo, Modo, Matriculados)
```

## 2. Escenarios

- Archivos: `<RutaDatos>/escenarios/<nombre>.json`. El nombre solo admite `[a-z0-9-]{1,50}`; cualquier otro (`..`, separadores, mayúsculas, unidades) responde "escenario no encontrado" sin tocar el disco. La ruta final se normaliza y debe quedar dentro de la carpeta.
- `RutaDatos` se resuelve como en el simulador de Canvas: absoluta tal cual; relativa, contra `ContentRootPath` y sus carpetas superiores hasta la raíz del repositorio (máximo 8 niveles).
- El `id` de cada participante cumple `[A-Za-z0-9._-]{1,64}`: no admite `:`, que es el separador de la clave de idempotencia.
- Archivo máximo: 1 MB; hasta 500 eventos por escenario; se listan como máximo 100 escenarios, en orden alfabético.
- Se leen en cada llamada (sin caché): editar un JSON no requiere reiniciar la API.
- Los 9 escenarios del contrato: `asistencia-normal`, `llegada-tarde`, `reconexiones`, `salida-temprana`, `no-identificados`, `eventos-duplicados`, `eventos-desordenados`, `salida-sin-entrada`, `conectado-al-finalizar`.

## 3. Modos de tiempo

Los escenarios expresan cada evento como `offset_minutes` desde el inicio real de la sesión.

| Modo | Instante | Uso |
|---|---|---|
| `Escalado` (por defecto) | `InicioReal + desfase / DuracionNominal × (FinEfectivo − InicioReal)` | Demostraciones: una clase de 5 minutos reproduce la "forma" de una de 90. **Nunca** produce eventos posteriores a `FinEfectivo` (se recortan a `FinEfectivo`). |
| `Real` | `InicioReal + desfase` | Pruebas con horarios reales. Puede producir eventos posteriores a `FinEfectivo` o a la hora actual; el motor los clasificará (`EVENTO_FUTURO`, `AJUSTADO_AL_FIN`...). |

- `FinEfectivo = FinReal ?? ahora` (lo calcula el llamador).
- En ambos modos el desfase se redondea al segundo (punto medio, lejos de cero). Las claves de idempotencia tienen resolución de un segundo.
- Los desfases negativos producen eventos anteriores a `InicioReal` (ingresos anticipados: `AJUSTADO_AL_INICIO` si están dentro de la anticipación).
- Las fechas `Unspecified` se interpretan como UTC; los eventos salen con `Kind = Utc`.
- `Escalado` con `FinEfectivo < InicioReal` → error `CONTEXTO_INVALIDO`.

## 4. Marcadores

- `{matriculado:N}` en `user_name` o `email` se sustituye por el N-ésimo (desde 1) de `ContextoReunion.Matriculados` (`NombreCompleto` / `EmailInstitucional`). El orden lo fija el llamador (por `NumeroCuenta`).
- Si no hay suficientes matriculados, **todos los eventos de ese participante se omiten**, sin excepción. El lote informa cuántos en `ParticipantesOmitidos`, y el proveedor registra ese conteo en el log (nunca nombres ni correos).
- Un marcador solo en `user_name` (con `email: null`) produce un participante con el nombre de un estudiante pero sin correo: queda **no identificado** y se puede vincular manualmente.
- Los correos literales solo pueden ser ficticios `@invitado.zoom.test`; cualquier otro correo hace que el escenario se rechace por formato. Así ningún escenario guarda datos personales.

## 5. Generador aleatorio (`GenerarAleatorio`)

| Parámetro | Límite |
|---|---|
| `Participantes` | 1–60 |
| `PorcentajeNoIdentificados` | 0–50 |
| `ReconexionesMaximas` | 0–5 |

- `new Random(semilla)`: **misma semilla + mismo contexto → exactamente los mismos eventos** (mismo orden, instantes, identificadores, nombres y correos).
- Invitados = `round(Participantes × Porcentaje / 100)` (punto medio, lejos de cero). El resto se elige al azar, sin repetir, entre los matriculados. Si no hay suficientes matriculados se generan **menos** participantes (no se inventan estudiantes) y la diferencia se informa en `ParticipantesOmitidos`; con 0 matriculados y 0 % el lote sale vacío.
- Invitados: nombre genérico (`Invitado 01`, `Oyente 02`...) y correo `invitadoNN@invitado.zoom.test`, o `null` (30 %).
- Perfiles por participante: llegada puntual (70 %, primer 5 % de la clase), tarde (20 %, entre el 10 % y el 50 %) o muy tarde (10 %, entre el 50 % y el 80 %); salida al final (65 %, último 3 %), temprana (20 %) o sin salida (15 %, queda conectado); de 0 a `ReconexionesMaximas` reconexiones.
- Todos los instantes caen en `[InicioReal, FinEfectivo]` (en ambos modos), con segundos enteros desde `InicioReal`; los de un mismo participante son distintos, así que el generador nunca produce duplicados. Los eventos de cada participante alternan ingreso/salida y empiezan por un ingreso.
- Como máximo 500 eventos por lote: si hace falta, se recortan reconexiones (cada participante conserva su ingreso y su salida).
- Identificadores: `SIM-R{semilla en hexadecimal, 8 dígitos}-{NN}` (por ejemplo `SIM-R0000002A-01` para la semilla 42), compatibles con `[A-Za-z0-9._-]{1,64}`. Distintas semillas no reutilizan identificadores en la misma reunión.
- Orden de salida: cronológico; en el mismo instante, salidas antes que ingresos; luego por identificador.

## 6. Errores

Todos son `ProveedorReunionException` con un mensaje seguro (sin rutas absolutas, correos ni nombres; solo el nombre del archivo, el número de evento o de línea y el campo). El código va en la propiedad `ProveedorReunionException.Codigo` (constantes en la misma clase: `ProveedorReunionException.EscenarioNoEncontrado`, etc.):

| `Codigo` | Caso | Respuesta sugerida |
|---|---|---|
| `ESCENARIO_NO_ENCONTRADO` | El escenario no existe o su nombre no cumple `[a-z0-9-]{1,50}` | 404 |
| `PARAMETROS_INVALIDOS` | Parámetros del generador fuera de los límites | 400 |
| `CONTEXTO_INVALIDO` | Sin `IdReunionExterna`, modo no definido, matriculados incompletos, o `FinEfectivo < InicioReal` | 422 (no debería ocurrir si el servicio construye bien el contexto) |
| `LECTURA_FALLIDA` | No existe la carpeta de escenarios, archivo ilegible o mayor de 1 MB | 500 genérico |
| `FORMATO_INVALIDO` | JSON roto o campos fuera de las reglas (ver el README de los escenarios) | 500 genérico |


## 7. Reemplazo por una integración real futura (`ZoomWebhookAdapter`)

**Esta integración no existe.** Si algún día se implementa, el diseño permite agregarla sin tocar el motor:

1. Un adaptador (por ejemplo `ZoomWebhookAdapter`) recibiría los webhooks `meeting.participant_joined` / `meeting.participant_left` en un endpoint propio, verificaría la firma (`x-zm-signature`) y la validación de URL de Zoom, y los traduciría a `EventoReunionExterno` (`participant.id` → `IdParticipante`, `join_time`/`leave_time` → `OcurridoEnUtc`).
2. Entregaría `LoteEventosReunion` con su propio `Proveedor` (por ejemplo `"Zoom"`) al mismo motor de ingesta, que ya aplica idempotencia, ventana, emparejamiento e intervalos.
3. Los escenarios y el generador (`ObtenerEscenario`, `GenerarAleatorio`) son propios del simulador; un adaptador real probablemente implementaría otro puerto (de recepción) en lugar de `IMeetingEventSource`, o lanzaría "no admitido" en esos métodos.
4. Habría que resolver: credenciales fuera de archivos versionados, la correspondencia entre reuniones reales y sesiones, y la retirada del distintivo "Datos simulados" solo para los datos que no sean simulados.

Pendiente registrado: P-12 en `docs/pendientes.md`.

## 8. Notas para clientes (Flutter)

- La app nunca habla con Zoom: usa solo los endpoints de la API (`GET /api/simulador/zoom/escenarios`, `POST /api/sesiones/{id}/simulador/zoom/escenarios/{nombre}`, `POST /api/sesiones/{id}/simulador/zoom/aleatorio`...). Debe rotular estas acciones como "Simulador" y los resultados como "Datos simulados".
- Para una demostración en vivo conviene el modo `Escalado` con la sesión `EnCurso`: los eventos quedan entre el inicio real y "ahora".
- Repetir el mismo escenario sobre la misma reunión con los mismos horarios es idempotente (todo duplicado). En modo `Escalado` con la sesión `EnCurso`, `FinEfectivo = ahora` cambia en cada llamada, así que los instantes (y las claves) cambian.
- **Participantes omitidos:** `LoteEventosReunion.ParticipantesOmitidos` informa cuántos participantes no se generaron por falta de matriculados (marcadores `{matriculado:N}` sin matriculado en un escenario, o participantes pedidos al generador que no se pudieron tomar de los matriculados). Conviene mostrarlo al docente como aviso informativo.
