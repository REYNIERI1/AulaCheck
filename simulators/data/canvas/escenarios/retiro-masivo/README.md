# Escenario: retiro-masivo

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/retiro-masivo` y sincronizar el periodo `2026-III`.

**Requisito previo:** sincronizar antes el periodo por defecto (`simulators/data/canvas`), que crea 11 matrículas **administradas**:
PM1 {4023, 4025}, BD1 {4024, 4027}, RED {4026, 4029} e IS1 {4028, 4030, 4031, 4033, 4034}.

**Cambio (35 inscripciones):**
| Inscripción | Cambio | Efecto esperado |
|---|---|---|
| `4023`, `4025` (PM1) | `deleted` | 2 de 2 administradas (100 %), pero no son más de 2 → **se retiran** |
| `4024` (BD1) | `deleted` | 1 de 2 (50 %, no supera el 50 %) → **se retira** |
| `4026` (RED) | **ausente** del archivo (curso presente) | 1 de 2 → **se retira** |
| `4028`, `4030`, `4031`, `4033`, `4034` (IS1) | `deleted` | 5 de 5 (100 % y más de 2) → **bloqueado**: advertencia `RETIRO_MASIVO_BLOQUEADO` para `SIM-CANVAS-COURSE-1004`; las 5 siguen activas |
| `4001` (demo 2001 en PM1) | `deleted` | Matrícula **manual** (sin vínculo `Matricula`) → **no se retira** |

**Resultado esperado** (reglas 5 y 6 y "Precisiones" del contrato, con el umbral por defecto: 50 % y mínimo 2): `Exitosa`.

| Bloque | Creados | Vinculados | Sin cambios | Omitidos |
|---|---|---|---|---|
| Cursos | 0 | 0 | 4 | 1 (`1005`) |
| Estudiantes | 0 | 0 | 15 | 0 |

| Matrículas | creadas | reactivadas | retiradas | sinCambios | omitidas |
|---|---|---|---|---|---|
| | 0 | 0 | 4 (`4023`, `4024`, `4025`, `4026`) | 25 | **7** |

- `omitidas` = 7. La precisión del contrato cuenta en `omitidas` los retiros cancelados por el umbral:
  - 2 inscripciones del curso `1005`, omitido por no tener docente (`4035`, `4036`);
  - 5 retiros de IS1 bloqueados (`4028`, `4030`, `4031`, `4033`, `4034`).
- `sinCambios` = 25:
  - 21 matrículas demo ya activas (`4002…4022`);
  - `4001`: inscripción inactiva con matrícula manual;
  - `4032`: inactiva y sin matrícula;
  - `4027` y `4029`: administradas y ya activas.
- Comprobación: 25 + 3 retiradas por inscripción (`4023`, `4024`, `4025`) + 7 omitidas = 35 inscripciones. El cuarto retiro, `4026`, es la ausente.
- `advertencias`: `RETIRO_MASIVO_BLOQUEADO` (Curso, `1004`; 5 retiros de 5 administradas activas) y `DIFERENCIA_DATOS` (`2010`).
- `errores`: `DOCENTE_NO_ENCONTRADO` (`1005`).
- Repetir este escenario no cambia nada: da `retiradas` = 0, `sinCambios` = 28 y `omitidas` = 7.
  - `sinCambios` sube a 28 porque `4023`, `4024` y `4025` pasan a ser inscripciones inactivas con una matrícula ya retirada.
  - La matrícula de `4026`, ya retirada, deja de ser candidata.
  - El bloqueo de IS1 se repite.

**Verificación posterior:** al volver a sincronizar el periodo por defecto, se espera `matriculas.reactivadas` = 4.
