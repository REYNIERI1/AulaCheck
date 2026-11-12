# Datos del simulador Canvas (CanvasSimulator)

> **Todo es ficticio y simulado.** Estos archivos JSON no provienen de Canvas ni de ningún servicio externo, y AulaCheck **no tiene ninguna integración real con Canvas**. Los lee `SimulatedCanvasProvider` (proyecto `AulaCheck.Integrations`), cuyo `Proveedor` es `"CanvasSimulator"`.
> Nombres con prefijo `[DEMO] `, correos `@demo.aulacheck.test` (dominio reservado), números de cuenta `DEMO-…` e identificadores `SIM-CANVAS-…`.

Contrato: `docs/contrato-api.md`, sección "Fase 5".

## Estructura

```
simulators/data/canvas/
  2026-III/                  <- periodo por defecto (Integrations:Canvas:RutaDatos apunta a esta carpeta padre)
    manifest.json
    courses.json
    users.json
    enrollments.json
  escenarios/<nombre>/2026-III/...   <- escenarios de QA (misma estructura; no son el periodo por defecto)
  escenarios/<nombre>/README.md
```

Para probar un escenario, se apunta `Integrations:Canvas:RutaDatos` a `simulators/data/canvas/escenarios/<nombre>` y se sincroniza el periodo `2026-III`. El proveedor lee `<RutaDatos>/<periodo>/`.

Los archivos son UTF-8 sin BOM. `courses.json`, `users.json` y `enrollments.json` son arreglos JSON en la raíz, al estilo de las respuestas de listas de la API de Canvas.

## Formato (tipo Canvas)

### `manifest.json`
| Campo | Tipo | Descripción |
|---|---|---|
| `simulado` | bool | Siempre `true`. |
| `proveedor` | string | Siempre `"CanvasSimulator"`. |
| `periodo` | string | Periodo de la instantánea (`"2026-III"`). |
| `generadoEnUtc` | string ISO 8601 (UTC, `Z`) | Momento de generación de la instantánea. |
| `completo` | bool | `false` indica una instantánea parcial: la sincronización se aborta. |
| `totales` | objeto | `{ "cursos", "estudiantes", "inscripciones" }`: conteos declarados. |

### `courses.json` (inspirado en `Course` de Canvas)
| Campo | Ejemplo |
|---|---|
| `id` | `"SIM-CANVAS-COURSE-1001"` |
| `course_code` | `"DEMO-PM1"` |
| `name` | `"[DEMO] Programación Móvil I"` |
| `section` | `"DEMO"` (en Canvas real las secciones son otro recurso; aquí se simplifica a un campo) |
| `term` | `"2026-III"` (en Canvas real es un objeto `term`; aquí se simplifica al nombre) |
| `teacher_email` | `"docente01@demo.aulacheck.test"` |
| `workflow_state` | `"available"` (informativo; el proveedor no lo usa) |

### `users.json` (inspirado en `User` de Canvas)
| Campo | Ejemplo |
|---|---|
| `id` | `"SIM-CANVAS-USER-2001"` |
| `sis_user_id` | `"DEMO-0001"` (número de cuenta) |
| `name` | `"[DEMO] Ana Castillo Reyes"` |
| `login_id` | `"estudiante01@demo.aulacheck.test"` |
| `email` | `"estudiante01@demo.aulacheck.test"` |

### `enrollments.json` (inspirado en `Enrollment` de Canvas)
| Campo | Ejemplo |
|---|---|
| `id` | `"SIM-CANVAS-ENR-4001"` |
| `course_id` | `"SIM-CANVAS-COURSE-1001"` |
| `user_id` | `"SIM-CANVAS-USER-2001"` |
| `type` | `"StudentEnrollment"` (todas las inscripciones son de estudiante) |
| `enrollment_state` | `"active"` · `"inactive"` · `"deleted"` |

## Mapeo a los tipos neutrales del puerto `ICanvasProvider`

El motor de sincronización solo ve los tipos neutrales; estos nombres de campo son asunto exclusivo de `SimulatedCanvasProvider`.

| Tipo neutral | Campo | Origen JSON |
|---|---|---|
| `InstantaneaCanvas` | `Proveedor` | `manifest.proveedor` (el proveedor debe verificar que sea `"CanvasSimulator"` y que `simulado` sea `true`) |
| | `Periodo` | `manifest.periodo` (no el nombre de la carpeta; así se detecta `periodo-distinto`) |
| | `GeneradaEnUtc` | `manifest.generadoEnUtc` (como `DateTimeKind.Utc`) |
| | `Completa` | `manifest.completo` |
| `TotalesDeclarados` | `Cursos`, `Estudiantes`, `Inscripciones` | `manifest.totales.cursos`, `.estudiantes`, `.inscripciones` |
| `CursoExterno` | `IdExterno` | `courses[].id` |
| | `Codigo` | `courses[].course_code` |
| | `Nombre` | `courses[].name` |
| | `Seccion` | `courses[].section` |
| | `Periodo` | `courses[].term` |
| | `EmailDocente` | `courses[].teacher_email` |
| `EstudianteExterno` | `IdExterno` | `users[].id` |
| | `NumeroCuenta` | `users[].sis_user_id` |
| | `NombreCompleto` | `users[].name` |
| | `EmailInstitucional` | `users[].email` (si falta, `users[].login_id`) |
| `InscripcionExterna` | `IdExterno` | `enrollments[].id` |
| | `IdCursoExterno` | `enrollments[].course_id` |
| | `IdEstudianteExterno` | `enrollments[].user_id` |
| | `Activa` | `enrollments[].enrollment_state == "active"` (`inactive` y `deleted` → `false`) |

Comportamiento de `SimulatedCanvasProvider` (implementado; ver `backend/src/AulaCheck.Integrations/README.md`):
- Lanza `ProveedorExternoException` con un mensaje genérico, sin rutas absolutas ni datos personales, en estos casos:
  - JSON mal formado o tipos incorrectos;
  - falta un archivo o la carpeta;
  - falta un campo obligatorio;
  - `enrollment_state` desconocido;
  - el manifest no tiene `simulado: true` y `proveedor: "CanvasSimulator"`;
  - el periodo tiene caracteres fuera de `[A-Za-z0-9-]`.
- **No** valida reglas de negocio (totales, duplicados, referencias, periodo): devuelve los datos tal cual y es el motor quien aborta. Así los escenarios de QA llegan al motor.
- Los campos `workflow_state` (cursos) y `type` (inscripciones) son informativos y se ignoran. Las propiedades desconocidas también se ignoran.
- Ruta: `Integrations:Canvas:RutaDatos` (por defecto `simulators/data/canvas`, resuelta desde la raíz del contenido de la API subiendo hasta la raíz del repositorio).

## Periodo por defecto `2026-III`

Totales: **5 cursos, 15 estudiantes, 36 inscripciones**.

### Cursos
| IdExterno | Código | Docente (`teacher_email`) | Situación |
|---|---|---|---|
| `SIM-CANVAS-COURSE-1001` | `DEMO-PM1` | `docente01@…` | Demo (vínculo existente) |
| `SIM-CANVAS-COURSE-1002` | `DEMO-BD1` | `docente01@…` | Demo (vínculo existente) |
| `SIM-CANVAS-COURSE-1003` | `DEMO-RED` | `docente02@…` | Demo (vínculo existente) |
| `SIM-CANVAS-COURSE-1004` | `DEMO-IS1` "[DEMO] Ingeniería de Software I" | `docente02@…` (existe) | **Nuevo** → se crea |
| `SIM-CANVAS-COURSE-1005` | `DEMO-SO1` "[DEMO] Sistemas Operativos I" | `docente99@…` (**no existe**) | **Borde** → `DOCENTE_NO_ENCONTRADO` |

Todos tienen sección `DEMO` y periodo `2026-III`.

### Estudiantes
- `SIM-CANVAS-USER-2001…2010`: los 10 estudiantes demo, con el mismo número de cuenta (`DEMO-0001…0010`), nombre y correo (`estudiante01…10@…`) que `DemoDataSeeder`.
  - **Única diferencia intencional:** `SIM-CANVAS-USER-2010` trae el nombre `"[DEMO] Jorge A. Martínez Ruiz"` (en la base: `"[DEMO] Jorge Martínez Ruiz"`). Se espera la advertencia `DIFERENCIA_DATOS`, y el nombre local **no** se modifica.
- `SIM-CANVAS-USER-3001…3005`: **nuevos** (`DEMO-1001…1005`, `estudiante11…15@demo.aulacheck.test`): Karla Navarro Ortiz, Luis Ochoa Paredes, María Quintero Ramos, Néstor Salgado Torres, Olga Umaña Vargas (todos con prefijo `[DEMO] `).

### Inscripciones
| IdExterno | Contenido |
|---|---|
| `SIM-CANVAS-ENR-4001…4009` | PM1: estudiantes demo 2001–2009 (activas) |
| `SIM-CANVAS-ENR-4010…4015` | BD1: 2001–2005 y 2010 (activas) |
| `SIM-CANVAS-ENR-4016…4022` | RED: 2004–2010 (activas) |
| `4023`, `4024` | 3001 en PM1 y BD1 |
| `4025`, `4026` | 3002 en PM1 y RED |
| `4027`, `4028` | 3003 en BD1 e IS1 |
| `4029`, `4030` | 3004 en RED e IS1 |
| `4031` | 3005 en IS1 |
| `4032` | 3005 en PM1, **`inactive`** (borde: no debe crear matrícula) |
| `4033`, `4034` | Demo 2001 y 2005 en IS1 (curso nuevo) |
| `4035`, `4036` | 2002 y 3001 en SO1 (curso omitido) → inscripciones omitidas |

Las 22 inscripciones `4001…4022` reproducen exactamente las 22 matrículas demo, que son **manuales** (el seeder no crea vínculos `Matricula`): nunca se adoptan ni se retiran.

### Resultado esperado: primera sincronización de `2026-III` (base recién sembrada)
Resultado `Exitosa`.

| Bloque | Creados | Vinculados | Sin cambios | Omitidos | Otros |
|---|---|---|---|---|---|
| Cursos | 1 (`1004`) | 0 | 3 (`1001…1003`, vínculo existente) | 1 (`1005`) | |
| Estudiantes | 5 (`3001…3005`) | 0 | 10 (`2001…2010`, vínculo existente) | 0 | |
| Matrículas | 11 (`4023…4031`, `4033`, `4034`) | | 22 (`4001…4022`) + `4032`* | 2 (`4035`, `4036`) | reactivadas 0, retiradas 0 |

- `errores`: `DOCENTE_NO_ENCONTRADO` para `SIM-CANVAS-COURSE-1005`.
- `advertencias`: `DIFERENCIA_DATOS` para `SIM-CANVAS-USER-2010`.
- \* `4032` (inactiva y sin matrícula) no produce cambios. Si se cuenta como `sinCambios` (quedarían 23) o no se cuenta, depende de la implementación del motor. El contrato no lo fija.
- Si los vínculos demo no existieran, los 3 cursos y los 10 estudiantes demo saldrían como **vinculados** (por la clave `Codigo`+`Seccion`+`Periodo` y por el número de cuenta), en lugar de "sin cambios".

### Resultado esperado: segunda sincronización (misma instantánea)
Resultado `Exitosa`, sin cambios en los datos académicos.

| Bloque | Creados | Vinculados | Sin cambios | Omitidos |
|---|---|---|---|---|
| Cursos | 0 | 0 | 4 | 1 (`1005`) |
| Estudiantes | 0 | 0 | 15 | 0 |
| Matrículas | 0 (reactivadas 0, retiradas 0) | | 33 (+ `4032`*) | 2 |

Se repiten el error `DOCENTE_NO_ENCONTRADO` (`1005`) y la advertencia `DIFERENCIA_DATOS` (`2010`): son informativos, no cambios.

## Escenarios de QA (`escenarios/`)

Todos son copias del periodo por defecto con **un único defecto** (salvo `sin-cursos`). Cada carpeta tiene su `README.md`.

| Escenario | Defecto | Resultado esperado |
|---|---|---|
| `incompleto` | `completo: false` | `Fallida`, ningún cambio |
| `totales-incorrectos` | Declara 37 inscripciones; hay 36 | `Fallida`, ningún cambio |
| `json-invalido` | `enrollments.json` truncado (JSON roto) | Proveedor lanza `ProveedorExternoException` → `Fallida`, ningún cambio |
| `periodo-distinto` | `manifest.periodo = "2026-II"` en la carpeta `2026-III` | `Fallida`, ningún cambio |
| `sin-cursos` | Arreglos vacíos, totales 0 | `Fallida` ("no hay cursos"), ningún cambio |
| `ids-duplicados` | `SIM-CANVAS-ENR-4035` aparece dos veces | `Fallida`, ningún cambio |
| `referencia-inexistente` | `4036` apunta a `SIM-CANVAS-USER-3999` (no está en la instantánea) | `Fallida`, ningún cambio |
| `conflicto-identidad` | Nuevo `SIM-CANVAS-USER-3006` con la cuenta `DEMO-0003` y el correo de `estudiante04` (estudiantes **locales** distintos); se quitan de la instantánea `2003` y `2004` y sus inscripciones para que no haya `CLAVE_DUPLICADA` interna. Totales 5/14/32 | `Exitosa`; `3006` omitido con `CONFLICTO_IDENTIDAD` y su inscripción `4037` omitida (`omitidas` = 3) |
| `retiro-masivo` | 9 inscripciones `deleted` y 1 ausente (requiere sincronizar antes el periodo por defecto) | `Exitosa`; 4 retiros aplicados; los 5 retiros de IS1 bloqueados (`RETIRO_MASIVO_BLOQUEADO`) y contados en `omitidas` (= 7); la matrícula manual no se retira |
