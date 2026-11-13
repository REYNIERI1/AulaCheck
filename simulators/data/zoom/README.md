# Escenarios del simulador de Zoom (ZoomSimulator)

> **Todo es ficticio y simulado.** Estos archivos JSON no provienen de Zoom ni de ningún servicio externo, y AulaCheck **no tiene ninguna conexión real con Zoom**. Los lee `SimulatedZoomProvider` (proyecto `AulaCheck.Integrations`), cuyo `Proveedor` es `"ZoomSimulator"`.
> Los escenarios **no guardan datos personales**: los estudiantes se expresan con marcadores `{matriculado:N}` y los invitados usan nombres genéricos y correos `@invitado.zoom.test` (dominio reservado `.test`).

Contrato: `docs/contrato-api.md`, sección "Fase 7". Guía: [`docs/integracion/zoom-simulador.md`](../../../docs/integracion/zoom-simulador.md).

## Estructura

```
simulators/data/zoom/              <- Integrations:Zoom:RutaDatos (por defecto)
  README.md
  escenarios/<nombre>.json         <- un archivo por escenario; <nombre> cumple [a-z0-9-]{1,50}
```

Los archivos son UTF-8 sin BOM. Se ignoran los archivos cuyo nombre no cumple el patrón. El campo `nombre` debe coincidir con el nombre del archivo.

## Formato (inspirado en los webhooks `meeting.participant_joined` / `meeting.participant_left`)

```json
{
  "simulado": true,
  "proveedor": "ZoomSimulator",
  "nombre": "asistencia-normal",
  "descripcion": "Datos simulados. ...",
  "duracionNominalMinutos": 90,
  "eventos": [
    { "event": "meeting.participant_joined",
      "payload": { "participant": { "id": "SIM-P-0001", "user_name": "{matriculado:1}", "email": "{matriculado:1}" },
                   "offset_minutes": 0 } }
  ]
}
```

| Campo | Regla |
|---|---|
| `simulado` / `proveedor` | Obligatorios: `true` y `"ZoomSimulator"`. |
| `nombre` | Igual al nombre del archivo (sin `.json`). |
| `descripcion` | 1 a 300 caracteres. |
| `duracionNominalMinutos` | 1 a 1440. Base del modo `Escalado`. |
| `eventos` | 1 a 500 elementos. **El orden del archivo se conserva** (puede no ser cronológico). |
| `event` | `meeting.participant_joined` → `ParticipantJoined`; `meeting.participant_left` → `ParticipantLeft`. |
| `payload.participant.id` | `[A-Za-z0-9._-]{1,64}`. Identifica al participante dentro de la reunión. No admite `:` (separador de la clave de idempotencia). |
| `payload.participant.user_name` | `{matriculado:N}` (→ `NombreCompleto`) o un texto ficticio de 1 a 100 caracteres. |
| `payload.participant.email` | `{matriculado:N}` (→ `EmailInstitucional`), `null`, o un correo ficticio `...@invitado.zoom.test`. Cualquier otro correo se rechaza. |
| `payload.offset_minutes` | Desfase en minutos respecto del inicio real (admite decimales y negativos; -1440 a 1440). |

Diferencias con un webhook real de Zoom (simplificaciones deliberadas): no hay `event_ts`, `account_id` ni `payload.object`; el instante es un desfase y no `join_time`/`leave_time`; no hay firma.

**Convención de identificadores** (igual en todos los escenarios, para que repetir escenarios sobre la misma reunión sea coherente):
- `SIM-P-000N`: dispositivo principal de `{matriculado:N}`.
- `SIM-P-02NN`: segundo dispositivo de `{matriculado:NN}`.
- `SIM-P-01NN`: invitados y participantes sin correo.

**Marcadores:** `{matriculado:N}` es el N-ésimo de la lista de matriculados activos que entrega el llamador (orden por `NumeroCuenta`). Si `user_name` y `email` usan marcador, debe ser el mismo N. Si la asignatura tiene menos de N matriculados, **los eventos de ese participante se omiten** (sin error; el lote informa cuántos en `ParticipantesOmitidos`).

**Tiempos:** `Real`: `InicioReal + desfase`. `Escalado`: `InicioReal + desfase / duracionNominalMinutos × (FinEfectivo − InicioReal)`, nunca después de `FinEfectivo`. En ambos modos el desfase se redondea al segundo.

## Escenarios y resultado esperado

**Supuestos:** modo `Real`; sesión `Finalizada` con `FinReal = InicioReal + 90 min`; ingesta dentro del margen (por ejemplo, `ahora = FinReal + 5 min`); anticipación de 60 min; al menos 5 matriculados activos; reunión sin eventos previos. Los tiempos se expresan en minutos desde `InicioReal`. "Matriculado N" es el estudiante del marcador `{matriculado:N}`.

Calculado aplicando las reglas 3, 4 y 7 del contrato y contrastado con `ClaveIdempotenciaZoom`, `ClasificadorVentana` y `ConstructorIntervalos` (programa temporal).

| Escenario | Recibidos | Nuevos | Duplicados | Aceptados | Rechazados | Anomalías | No identificados |
|---|---|---|---|---|---|---|---|
| `asistencia-normal` | 10 | 10 | 0 | 10 | 0 | `AJUSTADO_AL_INICIO` (SIM-P-0001, -3) | 0 |
| `llegada-tarde` | 10 | 10 | 0 | 10 | 0 | ninguna | 0 |
| `reconexiones` | 19 | 19 | 0 | 19 | 0 | `INGRESO_REPETIDO` (SIM-P-0002, 5) | 0 |
| `salida-temprana` | 8 | 8 | 0 | 8 | 0 | ninguna | 0 |
| `no-identificados` | 10 | 10 | 0 | 10 | 0 | ninguna | 3 (SIM-P-0101, SIM-P-0102, SIM-P-0103) |
| `eventos-duplicados` | 11 | 6 | 5 | 6 | 0 | ninguna | 0 |
| `eventos-desordenados` | 8 | 8 | 0 | 8 | 0 | ninguna | 0 |
| `salida-sin-entrada` | 6 | 6 | 0 | 6 | 0 | `SALIDA_SIN_ENTRADA` ×2 (SIM-P-0001, 60; SIM-P-0003, 50) | 0 |
| `conectado-al-finalizar` | 5 | 5 | 0 | 5 | 0 | `AJUSTADO_AL_FIN` (SIM-P-0002, 92) | 1 (SIM-P-0101) |

**Intervalos por estudiante** (`reconexiones = intervalos − 1`):

| Escenario | Matriculado 1 | Matriculado 2 | Matriculado 3 | Matriculado 4 | Matriculado 5 |
|---|---|---|---|---|---|
| `asistencia-normal` | [0–90] | [0–89] | [0–90] | [1–90] | [2–88] |
| `llegada-tarde` | [0–90] | [1–90] | [20–90] | [35–90] | [60–90] |
| `reconexiones` | [0–20] [22–50] [51–90] (2 reconexiones) | [1–30] [40–90] (1) | [0–90] | [0–90] | — |
| `salida-temprana` | [0–90] | [0–30] | [0–60] | [2–45] | — |
| `no-identificados` | [0–90] | [0–90] | — (entra sin correo: no identificado) | — | — |
| `eventos-duplicados` | [0–90] | [0–90] | [5–85] | — | — |
| `eventos-desordenados` | [0–40] [45–90] (1) | [0–90] | [10–70] | — | — |
| `salida-sin-entrada` | sin intervalos (sin participación) | [0–90] | [0–30] | — | — |
| `conectado-al-finalizar` | [0–90] (cerrado en `FinReal`) | [0–90] (salida ajustada) | [30–90] (cerrado en `FinReal`) | — | — |

**Detalle por escenario:**
- `asistencia-normal`: 5 matriculados. SIM-P-0001 entra 3 min antes del inicio (dentro de la anticipación): se acepta y el intervalo empieza en 0 (`AJUSTADO_AL_INICIO`). Salidas en 88–90.
- `llegada-tarde`: llegadas en 0, 1, 20, 35 y 60; todos salen en 90. Si la tolerancia de la sesión es menor que 20 min, los matriculados 3, 4 y 5 llegan tarde (la clasificación es de la Fase 8).
- `reconexiones`:
  - Matriculado 1: entra, sale y reingresa dos veces → 3 intervalos.
  - Matriculado 2: un segundo ingreso a los 5 min con el intervalo abierto → `INGRESO_REPETIDO` (se ignora); luego sale en 30 y vuelve en 40.
  - Matriculado 3: segundo dispositivo `SIM-P-0203` (45–60) solapado con el principal (0–90) → se unen en un único intervalo.
  - Matriculado 4: sale y reingresa en el mismo instante (10): en el mismo instante la salida va antes que el ingreso; los intervalos [0–10] y [10–90] se tocan y se unen en [0–90].
- `salida-temprana`: salidas en 30, 45 y 60; el matriculado 1 se queda hasta 90.
- `no-identificados`: SIM-P-0101 con correo ficticio desconocido; SIM-P-0102 sin correo; SIM-P-0103 usa el nombre del matriculado 3 pero sin correo → no identificado, candidato a **vinculación manual** (al vincularlo quedaría [3–85]).
- `eventos-duplicados`: el ingreso del matriculado 1 llega 3 veces y su salida 2; el ingreso del matriculado 2 llega 2 veces; el matriculado 3 tiene un ingreso en 5 y otro en 5.005 min (5 min 0,3 s), que tras redondear al segundo es el mismo evento → 5 duplicados. Reenviar el escenario completo a la misma reunión da 11 duplicados y 0 nuevos.
- `eventos-desordenados`: el archivo empieza por salidas; el constructor ordena por instante y el resultado es el mismo que en orden cronológico.
- `salida-sin-entrada`: el matriculado 1 solo tiene una salida (60) → `SALIDA_SIN_ENTRADA`, no se inventa intervalo. El matriculado 3 sale en 30 y vuelve a "salir" en 50 → la segunda es `SALIDA_SIN_ENTRADA`.
- `conectado-al-finalizar`: los matriculados 1 y 3 y el invitado SIM-P-0101 nunca salen; con la sesión `Finalizada` sus intervalos se cierran en `FinReal` (con la sesión `EnCurso` quedarían con salida `null`). El matriculado 2 sale en 92 (después de `FinReal`) → se acepta y se ajusta a 90 (`AJUSTADO_AL_FIN`). Si la ingesta ocurre antes de `InicioReal + 92`, esa salida es `EVENTO_FUTURO`.

**Otros supuestos:**
- Con menos de 5 matriculados se omiten los participantes cuyo marcador no existe (por ejemplo, con 2 matriculados `asistencia-normal` produce 4 eventos).
- En modo `Escalado` la forma se conserva, pero los instantes cambian; además ningún evento supera `FinEfectivo` (la salida en 92 de `conectado-al-finalizar` se recorta a `FinEfectivo` y no hay `AJUSTADO_AL_FIN`).
- Fuera del margen (`ahora > FinReal + 15 min`) todos los eventos se guardan como `Rechazado` `EVENTO_TARDIO`.
