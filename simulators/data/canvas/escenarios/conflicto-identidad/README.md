# Escenario: conflicto-identidad

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/conflicto-identidad` y sincronizar el periodo `2026-III`.

**Cambios respecto al periodo por defecto:**
1. Se agrega el usuario `SIM-CANVAS-USER-3006` ("[DEMO] Persona en conflicto de identidad"), sin vínculo previo, con:
   - `sis_user_id` = `DEMO-0003` (número de cuenta del estudiante demo 3 **de la base local**);
   - `email` = `estudiante04@demo.aulacheck.test` (correo del estudiante demo 4 **de la base local**).
   Se agrega también su inscripción activa `SIM-CANVAS-ENR-4037` en `SIM-CANVAS-COURSE-1001`.
2. Se **quitan** de la instantánea los usuarios `SIM-CANVAS-USER-2003` y `SIM-CANVAS-USER-2004` y sus 5 inscripciones (`4003`, `4004`, `4012`, `4013` y `4016`).
   - Así el número de cuenta y el correo de `3006` no se repiten **dentro** de la instantánea. Si se repitieran, la validación previa abortaría con `CLAVE_DUPLICADA` (`Fallida`) y nunca se llegaría a la regla 3 (defecto D5-1).
   - El conflicto queda **solo contra la base local**: la cuenta apunta al estudiante demo 3 y el correo al estudiante demo 4.

Totales del manifest: **5 cursos, 14 estudiantes, 32 inscripciones**.

Quitar a 2003 y 2004 no retira nada:
- sus 5 matrículas demo son **manuales** (el seeder no crea vínculos `Matricula`), y las matrículas manuales nunca se retiran;
- además, los estudiantes locales 3 y 4 quedan **protegidos** por el conflicto (precisión "Umbral de retiro" del contrato);
- un estudiante ausente de la instantánea no se modifica (la sincronización no retira ni desactiva estudiantes).

## Resultado esperado

Según `docs/contrato-api.md`, Fase 5: regla 3, regla 9 y "Precisiones" (conteo de matrículas). Umbral por defecto (50 % y mínimo 2).

En ambos casos el resultado es **`Exitosa`**:
- `3006` se **omite** con el error `CONFLICTO_IDENTIDAD`;
- su inscripción `4037` se cuenta en `omitidas`, sin un error propio, porque el error ya está en el estudiante;
- no se modifica a ninguno de los dos estudiantes demo (3 y 4), ni a sus matrículas, ni se crea ningún estudiante con esa cuenta o ese correo.

### A. Sobre una base recién sembrada (sin sincronizaciones previas)

| Bloque | Creados | Vinculados | Sin cambios | Omitidos |
|---|---|---|---|---|
| Cursos | 1 (`1004`) | 0 | 3 (`1001…1003`) | 1 (`1005`) |
| Estudiantes | 5 (`3001…3005`) | 0 | 8 (`2001`, `2002`, `2005…2010`) | 1 (`3006`) |

| Matrículas | creadas | reactivadas | retiradas | sinCambios | omitidas |
|---|---|---|---|---|---|
| | 11 (`4023…4031`, `4033`, `4034`) | 0 | 0 | 18 | 3 (`4035`, `4036`, `4037`) |

- `sinCambios` = 18:
  - 17 matrículas demo ya activas: PM1 `4001`, `4002`, `4005…4009`; BD1 `4010`, `4011`, `4014`, `4015`; RED `4017…4022`;
  - más `4032` (inactiva y sin matrícula).
- `errores`, en este orden:
  1. `DOCENTE_NO_ENCONTRADO` (Curso, `SIM-CANVAS-COURSE-1005`);
  2. `CONFLICTO_IDENTIDAD` (Estudiante, `SIM-CANVAS-USER-3006`).
  El detalle es un texto genérico: no incluye `DEMO-0003` ni `estudiante04@…`.
- `advertencias`: `DIFERENCIA_DATOS` (Estudiante, `SIM-CANVAS-USER-2010`).

### B. Después de sincronizar el periodo por defecto (`simulators/data/canvas`)

| Bloque | Creados | Vinculados | Sin cambios | Omitidos |
|---|---|---|---|---|
| Cursos | 0 | 0 | 4 | 1 (`1005`) |
| Estudiantes | 0 | 0 | 13 | 1 (`3006`) |

| Matrículas | creadas | reactivadas | retiradas | sinCambios | omitidas |
|---|---|---|---|---|---|
| | 0 | 0 | 0 | 29 | 3 (`4035`, `4036`, `4037`) |

- Los mismos `errores` y `advertencias` que en el caso A.
- Repetir la sincronización con este escenario da exactamente el caso B (idempotencia).
