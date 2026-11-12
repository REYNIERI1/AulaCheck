# QA – Fase 5: simulador Canvas, adaptador y sincronización

- **Fecha:** 2026-11-11
- **Responsable:** qa-tester
- **Alcance:** `ValidadorInstantanea`, `PlanificadorSincronizacion`, `UmbralRetiro` y `SincronizacionCanvasOptionsValidator`, `SincronizacionCanvasService`, `ConsultaSincronizacionesService`, `DetalleSincronizacionJson`, `SimulatedCanvasProvider` (y `CanvasDataPathResolver` a través de él), repositorios EF de la sincronización (`SincronizacionCanvasRepositories.cs`: bitácora, lector, aplicador y `sp_getapplock`) e `IntegracionesCanvasController`. Regresión de las 1211 pruebas anteriores.
- **Fuente de verdad:** `docs/contrato-api.md`, "Fase 5" y sus "Precisiones"; `simulators/data/canvas/README.md` y los README de cada escenario.
- **Recordatorio:** Canvas es un SIMULADOR (`CanvasSimulator`, datos ficticios). No existe integración real.

## Entorno y restricciones respetadas
- SDK .NET 10 local (`scripts\dotnet.ps1`), configuración `Release`. La API se hospedó solo en memoria (TestServer): no se abrió ningún puerto.
- Única base: **AulaCheckDB**. Sin migraciones, sin bases nuevas y sin cambiar el modo de recuperación.
- **Las pruebas no dejan datos.** Cada E2E:
  1. exige el estado inicial (Id máximos Asignaturas 3, Estudiantes 10, Matriculas 22, VinculosExternos 13 y 0 filas en Sincronizaciones); si no se cumple, no escribe nada;
  2. toma la huella de `huella-datos.sql` (las 13 tablas + TokensRevocados) y el estado de las 22 matrículas demo;
  3. usa un Administrador TEMPORAL [QA] (login real);
  4. en `finally` borra, en una sola transacción y en este orden: vínculos Matricula → matrículas creadas → vínculos de estudiantes y asignaturas nuevos → estudiantes y asignaturas nuevos → bitácoras (todo por encima de los Id máximos iniciales y con filtros `DEMO-IS1`/`DEMO-SO1`, `DEMO-1%` y `CanvasSimulator`); restaura el estado de las matrículas demo; borra el usuario temporal;
  5. exige: 0 filas en Sincronizaciones, 0 `DEMO-IS1`, 0 `DEMO-1xxx`, 13 vínculos, matrículas demo iguales y **huella idéntica** a la inicial.
- Las E2E comparten la colección `ColeccionE2E` (bloqueo entre procesos `BloqueoAulaCheckDb` con AulaCheck.DatabaseTests y ejecución en serie). El fixture de la colección verifica además, al final, los conteos de las 14 tablas y la huella de los datos no [QA].
- Los datos de prueba en archivos (variante de conflicto de identidad y JSON defectuosos) se escriben **dentro de la carpeta de salida de las pruebas** y se borran al terminar.
- Solo se escribió en `backend/tests/**` y en este archivo. No se modificó código de producción ni los datos del simulador. No se hicieron commits.
- La mitigación de enumeración (ADR 0003) no se probó, según lo indicado.

## Infraestructura de prueba nueva
- `backend/tests/Compartido/SincronizacionCanvasFalsa.cs` (enlazado en UnitTests e IntegrationTests): `BitacoraEnMemoria`, `EjecucionExclusivaEnMemoria` (semáforo sin espera que hace de `sp_getapplock`, con bloqueo forzado y retención del trabajo), `LectorEstadoEnMemoria`, `AplicadorEnMemoria` (aplica el plan al estado), `ProveedorCanvasFalso` (no es el simulador), `EstadoCanvasEnMemoria.Aplicar` (aplicación pura de un plan, con las restricciones únicas) y `EstadoCanvasEnMemoria.Demo` (equivalente en memoria de la base demo).
- `AulaCheck.UnitTests/Integraciones/Canvas.cs`: constructores de instantáneas y estados locales.
- `AulaCheck.IntegrationTests/Integraciones/CanvasFakeApiFactory.cs`: API con datos falsos, los 4 puertos de la sincronización en memoria, el simulador real y logs Trace capturados.
- `AulaCheck.IntegrationTests/E2E/CanvasE2E.cs`:
  - `CanvasE2EFactory`: API contra AulaCheckDB con `Integrations:Canvas:RutaDatos` configurable y un interceptor de EF Core opcional (`services.ConfigureDbContext`);
  - `FalloProgramado`: lanza una excepción en el guardado académico, en el de vínculos o en el cierre `Exitosa`;
  - `InsercionConcurrente`: confirma por otra conexión un estudiante con la cuenta `DEMO-1001` justo antes del guardado académico (edición manual simultánea determinista);
  - limpieza, huella, verificación del estado inicial y de la integridad.

## Compilación
`scripts\dotnet.ps1 build backend\AulaCheck.sln -c Release` → **0 advertencias, 0 errores**.

## Totales
`scripts\dotnet.ps1 test backend\AulaCheck.sln -c Release --no-build`

| Proyecto | Antes (Fase 4) | Ahora: total | Nuevas | Última suite completa | Mejor resultado |
|---|---|---|---|---|---|
| AulaCheck.UnitTests | 476 | 676 | +200 | 676/676 | 676/676 (3 corridas) |
| AulaCheck.DatabaseTests | 182 | 182 | 0 | 182/182 | 182/182 (aislada y en la última suite) |
| AulaCheck.IntegrationTests | 553 | 617 | +64 | **613/617** | 615/617 (proyecto solo) |
| **Total** | 1211 | **1475** | **+264** | **1471/1475** | |

- Nuevas: Unit 200 (`ValidadorInstantaneaTests`, `PlanificadorSincronizacionTests`, `SimulatedCanvasProviderTests`, `SincronizacionCanvasServiceTests`); integración con fakes 39 (`SincronizacionCanvasApiTests`); E2E 25 (`SincronizacionCanvasE2ETests`).
- **La suite completa no quedó en verde por el entorno, no por un defecto** (ver O5-9). Se ejecutó 3 veces y el proyecto IntegrationTests solo, 1 vez:

| Corrida | Unit | Database | Integration | Causa de los fallos |
|---|---|---|---|---|
| Suite 1 | 676/676 | 0/182 | 606/617 | Estancamiento de SQL Server (pruebas de 5–11 min). La colección E2E retuvo el bloqueo entre procesos > 10 min → DatabaseTests no lo obtuvo. 3 E2E de la Fase 3 fallaron en cascada por un usuario [QA] sin borrar. |
| Suite 2 | 676/676 | 0/182 | 596/617 | Igual (E2E de Canvas y de la Fase 4 `SesionesE2ETests` de 5–16 min). Los restos dejados por limpiezas agotadas hicieron fallar la precondición del resto de Canvas (sin escribir nada). |
| IntegrationTests solo | – | – | 615/617 | 2 E2E de la Fase 4 (`GestionAcademicaE2ETests`): tiempo de espera de SQL y un 500 de la API por el mismo motivo. Las 25 de Canvas, en verde. |
| Suite 3 (final) | 676/676 | **182/182** | **613/617** | 4 E2E de Canvas de 3–11 min: tiempo de espera SQL, login 500 por tiempo agotado y una 1.ª sincronización preparatoria `Fallida` por el mismo motivo. |

- Las 4 de la suite final pasan en las 5 ejecuciones aisladas de la batería (sección 3, "Repeticiones"). Todos los fallos de la suite son `SqlException`/`TimeoutException` de tiempo agotado, o consecuencias directas (500, cascadas o bloqueo entre procesos). Ninguno es una aserción de comportamiento de la sincronización.
- **Línea base:** con la configuración actual del equipo, Fase 4 (`GestionAcademicaE2ETests` y `SesionesE2ETests`, que no se modificaron) también falla por tiempo agotado. Antes de la Fase 5, la suite completa tardaba ~1,5 min; ahora, 26–45 min, por los estancamientos.

## 1. Unitarias (puras, sin base)
### ValidadorInstantanea (cada código de aborto)
- `INSTANTANEA_INVALIDA`: instantánea nula, listas o totales nulos, otro proveedor (también `canvassimulator` en minúsculas y vacío).
- `INSTANTANEA_INCOMPLETA`, `PERIODO_NO_COINCIDE` (de la instantánea y de un curso; el periodo se compara recortado y sin distinguir mayúsculas), `TOTALES_NO_COINCIDEN` (cada uno de los 3 totales), `SIN_CURSOS` (aunque los totales 0/0/0 coincidan).
- `ID_EXTERNO_DUPLICADO` en cursos, estudiantes e inscripciones (sin distinguir mayúsculas y recortado).
- `CLAVE_DUPLICADA`: código+sección+periodo, número de cuenta, correo (recortado y en minúsculas) y par curso+estudiante.
- `REFERENCIA_INEXISTENTE` a curso y a estudiante.
- `DATOS_INVALIDOS`: id vacío o de 101, código 21, nombre 151, sección 11, periodo 21, correo sin `@`, con `@` al inicio o al final, de 257. Los límites exactos (100/20/150/10/20/256) son válidos.
- Tope de 100 errores + 1 resumen ("Hay 50 errores más…").
- Ningún detalle contiene correos ni números de cuenta.
- Los 9 escenarios leídos con el simulador dan el código esperado; el periodo por defecto y `retiro-masivo` no tienen errores. `conflicto-identidad` da `CLAVE_DUPLICADA` (**defecto D5-1**).

### PlanificadorSincronizacion (reglas 2 a 6 con estados locales falsos)
- **Regla 2:** creación (textos recortados, docente emparejado sin distinguir mayúsculas), vínculo por clave natural (sin distinguir mayúsculas), `DIFERENCIA_DATOS` sin sobrescribir y sin valores en el detalle, `VINCULO_EXISTENTE` (con sus inscripciones omitidas), `VINCULO_INVALIDO` (vínculo huérfano), `DOCENTE_NO_ENCONTRADO` (omite curso e inscripciones; nunca crea docentes).
- **Regla 3:** vínculo por número de cuenta y por correo (con advertencia de la cuenta distinta), `CONFLICTO_IDENTIDAD` (omitido con sus inscripciones, sin tocar a ninguno), `VINCULO_EXISTENTE` (local ya vinculado y dos externos que apuntan al mismo local), `VINCULO_INVALIDO` (huérfano: no se recrea ni se vincula por cuenta).
- **Regla 5:** matrícula nueva administrada; manual activa nunca adoptada ni retirada (activa, inactiva o ausente); manual retirada → `MATRICULA_MANUAL_RETIRADA` y omitida; reactivación solo de administradas; `ENTIDAD_INACTIVA` (asignatura o estudiante inactivos, también al reactivar); matrícula activa con entidad inactiva → sinCambios; retiro por inactiva y por ausente; curso ausente sin retiros; identificador de inscripción ya vinculado → `VINCULO_EXISTENTE`.
- **Umbral (límites exactos):** 1 de 1, 1 de 2 (50 %), **2 de 2** (no son más de 2), **3 de 6 (el 50 % justo)**, 3 de 7, 4 de 8, 5 de 10 → se retiran; **3 de 5**, 3 de 3, 3 de 4, 5 de 8, 6 de 10 → bloqueo con `RETIRO_MASIVO_BLOQUEADO` y los retiros en `omitidas`. Inactivas y ausentes suman. Umbral configurado (0/0, 100/0, 50/5). Un curso bloqueado no impide los retiros de otro. `UmbralRetiro.Bloquea` sin desbordamiento con `int.MaxValue`. Validador de opciones (0–100 y mínimo ≥ 0).
- **Estudiantes protegidos:** el local que podría corresponder a un omitido por `CONFLICTO_IDENTIDAD` o por `VINCULO_EXISTENTE` no se retira por "ausente".
- **Conteos según las precisiones:** inactiva sin matrícula, ya retirada (manual o administrada) o manual → sinCambios; activa con entidad inactiva → sinCambios; manual retirada, retiros bloqueados e inscripciones de cursos o estudiantes omitidos → omitidas.
- **Datos reales del simulador sobre el estado demo:** 1.ª sincronización `1|0|3|1 / 5|0|10|0 / 11|0|0|23|2`, `DOCENTE_NO_ENCONTRADO` (1005) y `DIFERENCIA_DATOS` (2010). Sin los vínculos demo: 3 cursos y 10 estudiantes **vinculados**.
- **IDEMPOTENCIA PURA:** aplicar el plan y volver a planificar con la misma instantánea → plan vacío y `0|0|4|1 / 0|0|15|0 / 0|0|0|34|2`, 2.ª y 3.ª vez, con el estado idéntico. También desde un estado vacío y en la secuencia por defecto → retiro-masivo → retiro-masivo (sin cambios) → por defecto (4 reactivadas) → por defecto (sin cambios).

### SimulatedCanvasProvider
- Lectura completa del 2026-III (5/15/36, `GeneradaEnUtc` con `Kind = Utc`, 4032 inactiva, 2010 con el nombre distinto) y de los 8 escenarios legibles, que se devuelven tal cual (sin reglas de negocio).
- `json-invalido` → `ProveedorExternoException` que nombra `enrollments.json`, sin excepción interna.
- **Navegación de rutas rechazada:** `..\..\x`, `../x`, `..`, `C:\x`, `C:`, `\\servidor\x`, `2026-III/../2026-III`, espacios, punto final, `%2e%2e`, vacío, **nulo**, **21 caracteres** y caracteres no ASCII. 20 caracteres se aceptan (sin datos → mensaje genérico).
- Carpeta de datos inexistente, archivos faltantes, manifest no simulado u otro proveedor, campos faltantes, fecha inválida, `enrollment_state` desconocido, elemento o archivo `null`, tipos incorrectos, comentarios, coma final, objeto en lugar de arreglo y archivo bloqueado → `ProveedorExternoException`.
- **Ningún mensaje** contiene rutas absolutas, `simulators`, `@` ni números de cuenta (los JSON de prueba incluyen correos y cuentas "secretos" que se comprueba que no aparecen). `email` vacío usa `login_id`. El `ToString()` de los records no muestra correos ni cuentas.

### Servicio con un proveedor FALSO (independencia)
- Con `ProveedorCanvasFalso` ("ProveedorFalso", sin simulador) el servicio sincroniza y registra ese proveedor en la bitácora y en la consulta del estado. El ensamblado Application no referencia Integrations ni Infrastructure.
- Periodo nulo, vacío, en blanco o de 21 → `Validacion` sin bitácora ni llamada al proveedor.
- Lectura fallida o instantánea inválida → `Fallida` sin pedir el bloqueo, sin leer el estado y sin aplicar.
- Bloqueo ocupado → `Conflicto` y bitácora `Fallida` con `SINCRONIZACION_EN_CURSO`.
- Bitácora `EnCurso` vieja → `Fallida` "Interrumpida" conservando su periodo; las de otro tipo no se tocan.
- Ejecución marcada interrumpida antes de obtener el bloqueo → `Conflicto` sin aplicar.
- `ConflictoConcurrenteException` → `CONFLICTO_CONCURRENTE`; otra excepción → `ERROR_INESPERADO` sin filtrar su mensaje (con correo y cuenta) ni a la bitácora ni a los logs; cancelación → `CANCELADA` y se relanza.
- Logs con solo Id, tipo y contadores; `Detalle` con la forma `{ periodo, resumen, errores, advertencias }`; `DetalleSincronizacionJson.Leer` nunca lanza; consulta ordenada por inicio e Id, paginada, 404 para otro tipo o Id ≤ 0.

## 2. Integración con fakes (API en memoria, sin base)
| Endpoint | Anónimo | Estudiante | Docente | Administrador |
|---|---|---|---|---|
| `POST /api/integraciones/canvas/sincronizaciones` | 401 | 403 | 403 | 201 |
| `GET /api/integraciones/canvas/sincronizaciones` | 401 | 403 | 403 | 200 |
| `GET /api/integraciones/canvas/sincronizaciones/{id}` | 401 | 403 | 403 | 200 |

- En 401 y 403 no se registra ninguna ejecución.
- 400: periodo ausente, nulo, vacío, en blanco y de 21 caracteres (clave `Periodo`, sin registrar); cuerpo mal formado; `pagina` 0/-1/abc, `tamano` 0/101/1.5.
- 201 con `Location` = `/api/integraciones/canvas/sincronizaciones/{id}`, que devuelve la misma ejecución. 404 para un id inexistente, 0, negativo, no numérico o de otro tipo.
- 409 (bloqueo ocupado) con ProblemDetails y la ejecución registrada `Fallida`. 8 POST simultáneos en memoria → 1 × 201 y 7 × 409, un solo plan aplicado y ninguna bitácora `EnCurso`.
- Forma exacta del JSON (`id, proveedor, tipo, periodo, inicioUtc, finUtc, resultado, resumen, errores, advertencias`), resumen del README e idempotencia por HTTP (2.ª y 3.ª: todo sinCambios, sin llamar al aplicador).
- **Ni el JSON ni los logs** (todos los niveles, Trace) contienen correos ni números de cuenta de la instantánea (criterio D-B1), ni rutas absolutas.

## 3. E2E contra AulaCheckDB
| Prueba | Resultado |
|---|---|
| 1.ª sincronización 2026-III | `Exitosa`, `1|0|3|1 / 5|0|10|0 / 11|0|0|23|2` (23 = 22 + 4032), `DOCENTE_NO_ENCONTRADO` 1005, `DIFERENCIA_DATOS` 2010. En la base: DEMO-IS1 de docente02 con su vínculo; 5 estudiantes DEMO-1001…1005 activos, sin usuario y con su vínculo; 11 matrículas activas con su vínculo Matricula; 0 vínculos Matricula en las 22 demo; 30 vínculos; el estudiante 10 conserva "[DEMO] Jorge Martínez Ruiz"; bitácora `Exitosa` con el Detalle JSON. |
| **IDEMPOTENCIA** (2.ª y 3.ª) | `Exitosa`, `0|0|4|1 / 0|0|15|0 / 0|0|0|34|2`, 0 creados. La huella de las tablas académicas y de VinculosExternos es **idéntica** a la de después de la 1.ª: solo cambia la bitácora. |
| Reinicio | Una nueva instancia de la API lista las 3 ejecuciones (de la más reciente a la más antigua) y devuelve la 1.ª con su resumen; 404 para un id inexistente. |
| 7 escenarios que abortan (sobre la base demo) y 5 de ellos después de una 1.ª sincronización | `Fallida` con el código correcto (`INSTANTANEA_INCOMPLETA`, `TOTALES_NO_COINCIDEN`, `LECTURA_FALLIDA`, `PERIODO_NO_COINCIDE`, `SIN_CURSOS`, `ID_EXTERNO_DUPLICADO`, `REFERENCIA_INEXISTENTE`), resumen en cero, **huella académica idéntica** (en particular, `sin-cursos` no retira nada) y bitácora `Fallida` registrada y cerrada. |
| `conflicto-identidad` (escenario del simulador) | `Fallida` `CLAVE_DUPLICADA`, sin cambios: **defecto D5-1**. |
| `conflicto-identidad` (variante válida de QA) | `Exitosa`; 3006 omitido con `CONFLICTO_IDENTIDAD` (sin la cuenta ni el correo en la respuesta), 4037 omitida, los estudiantes demo 3 y 4 y sus matrículas manuales intactos (huella idéntica). |
| `retiro-masivo` (después de la 1.ª) | `Exitosa`; retiradas 4 (4023–4026), creadas 0, reactivadas 0; IS1 bloqueado (`RETIRO_MASIVO_BLOQUEADO` 1004) con sus 5 matrículas activas; la manual 4001 no se retira; omitidas 7 (ver O5-2). Repetirlo no cambia nada. El periodo por defecto después: `reactivadas` = 4 y las 33 activas. |
| Concurrencia: 8 POST simultáneos × 3 rondas | En cada ronda: exactamente 1 × 201 `Exitosa` con la 1.ª y 7 × 409; ningún 500; conteos de UNA sola sincronización (1/5/11, 30 vínculos); 8 bitácoras, ninguna `EnCurso`; los 409 quedan `Fallida` con `SINCRONIZACION_EN_CURSO` o `INTERRUMPIDA`. |
| Concurrencia: CRUD simultáneo (6 rondas, desfases 0–60 ms) | Siempre consistente: o la sincronización crea a DEMO-1001 y el POST de estudiante da 409, o el CRUD gana y la sincronización lo **vincula** (`4|1|10|0`). Nunca 500 ni estado parcial. |
| Edición manual forzada (interceptor) | `Fallida` `CONFLICTO_CONCURRENTE`, rollback total (0 asignaturas, 0 matrículas, 13 vínculos; solo queda el estudiante "manual"); la siguiente sincronización lo vincula y aplica el resto. |
| Fallo a mitad de la aplicación (interceptor) en el guardado académico, en el de vínculos y en el cierre `Exitosa` | `Fallida` `ERROR_INESPERADO`, huella académica idéntica (ninguna fila ni vínculo parcial), bitácora cerrada, sin el mensaje de la excepción en la respuesta ni en los logs. La siguiente se aplica completa. |
| Bitácora interrumpida | Una fila `EnCurso` vieja insertada por la prueba: una sincronización que aborta en la validación no la toca (no toma el bloqueo); la siguiente que obtiene el bloqueo la marca `Fallida` "Interrumpida" y conserva su periodo. Una `EnCurso` de otro tipo no se toca. En el GET aparece la última. |
| Vínculo huérfano (caso de sql-specialist) | Ver la sección siguiente. |
| Logs E2E | Ninguna entrada contiene los 15 correos, las 15 cuentas ni el correo del docente inexistente. |

### Vínculo huérfano (VinculosExternos no tiene FK)
Después de una 1.ª sincronización se borró por SQL (dato de la prueba):
1. el estudiante DEMO-1005 con sus matrículas y sus vínculos Matricula; su vínculo `SIM-CANVAS-USER-3005` quedó huérfano;
2. después, la asignatura DEMO-IS1 con sus matrículas; su vínculo `SIM-CANVAS-COURSE-1004` quedó huérfano.

**Comportamiento observado (consistente, sin 500 ni duplicados):**
- Estudiante huérfano → `Exitosa`, error `VINCULO_INVALIDO` (`SIM-CANVAS-USER-3005`), `estudiantes.omitidos` 1 y sus inscripciones 4031 y 4032 en `omitidas` (`0|0|4|1 / 0|0|14|1 / 0|0|0|32|4`). **No se recrea** ni se vincula por número de cuenta. Huella académica sin cambios.
- Asignatura huérfana → `VINCULO_INVALIDO` (`SIM-CANVAS-COURSE-1004`), `cursos.omitidos` 2 y sus 5 inscripciones omitidas (`0|0|3|2 / 0|0|14|1 / 0|0|0|28|8`). Repetido 2 veces: idéntico y sin cambios.
- Valoración: el tratamiento es razonable y usa un código documentado en el contrato. Pero el huérfano **bloquea la entidad para siempre**: la sincronización nunca la vuelve a crear hasta que alguien borre el vínculo a mano, y no hay endpoint ni procedimiento documentado para hacerlo (ver O5-3).

### Repeticiones
Las E2E de sincronización y concurrencia se ejecutaron **5 veces** completas (2 durante la redacción y 3 al final, las 3 últimas junto con las 39 de integración con fakes): todas en verde, salvo la ejecución de la suite afectada por el estancamiento de SQL Server (O5-9).

| Ejecución | 8 POST simultáneos (3 rondas) | CRUD simultáneo (6 rondas) |
|---|---|---|
| Final 1 | 3 × (1 × 201 + 7 × 409) | 4 crea/409, 1 vincula/201, 1 `CONFLICTO_CONCURRENTE`/201 |
| Final 2 | 3 × (1 × 201 + 7 × 409) | 2 crea/409, 2 vincula/201, 2 `CONFLICTO_CONCURRENTE`/201 |
| Final 3 | 3 × (1 × 201 + 7 × 409) | 3 crea/409, 3 vincula/201 |

En todas: ningún 500, conteos de una sola sincronización y ninguna bitácora `EnCurso`.

Fallos durante la redacción, todos **de las propias pruebas** y ya corregidos: dos nombres por defecto de los constructores que generaban una `DIFERENCIA_DATOS` no buscada, y un conteo de inscripciones inactivas de `retiro-masivo` (son 10: 9 `deleted` + 4032).

## 4. Regresión
- Las 1211 pruebas anteriores: Unit 476 y Database 182 en verde. De las 553 de Integration, todas pasaron en al menos una corrida. Las únicas que fallaron (`GestionAcademicaE2ETests`, `SesionesE2ETests` y 3 de `AulaCheckDbE2ETests`) lo hicieron por tiempo agotado de SQL Server o en cascada por él, igual que en el "Fallo intermitente" de la Fase 4 (parte B).
- **Pendiente para el coordinador:** repetir la suite completa con el equipo menos cargado (memoria libre > 2–3 GB), para confirmar el verde completo.

## Defectos
### D5-1 (media; datos del simulador / documentación): el escenario `conflicto-identidad` no llega al motor — CORREGIDO (ver "Regresión")
- **Pasos:** `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/conflicto-identidad` y `POST /api/integraciones/canvas/sincronizaciones` `{ "periodo": "2026-III" }` (base demo o después de una 1.ª sincronización).
- **Esperado (README del escenario):** `Exitosa`; 3006 omitido con `CONFLICTO_IDENTIDAD`; `estudiantes.omitidos` = 1 y `matriculas.omitidas` = 3.
- **Obtenido:** `Fallida` con `CLAVE_DUPLICADA` (Estudiante `SIM-CANVAS-USER-3006`) y ningún cambio.
- **Causa:** `users.json` del escenario repite DENTRO de la instantánea la cuenta `DEMO-0003` (líneas 18 y 109) y el correo `estudiante04@demo.aulacheck.test` (líneas 27–28 y 111–112), porque 2003 y 2004 siguen en ella. La precisión "claves naturales duplicadas dentro de la instantánea → `CLAVE_DUPLICADA`" (`ValidadorInstantanea.cs`, líneas 142–145) aborta antes de llegar a la regla 3.
- **El motor sí cumple la regla 3:** la variante de QA (sin 2003 ni 2004 en la instantánea) da exactamente el resultado esperado (prueba `ConflictoIdentidad_VarianteValida_…`).
- **Propuesta (integration-specialist):** quitar del escenario a 2003 y 2004 y sus inscripciones (como la variante de QA) o usar la cuenta y el correo de estudiantes locales que no estén en la instantánea, y actualizar el README. Cuando se corrija, cambiar en las pruebas el caso `conflicto-identidad` (`ValidadorInstantaneaTests.EscenariosDelSimulador` y `SincronizacionCanvasE2ETests.EscenarioQueAborta_…`), que hoy fija el comportamiento observado.

## Observaciones
- **O5-2 (baja; documentación) — CORREGIDA (ver "Regresión"):** el README de `retiro-masivo` dice `omitidas` = 2, pero la precisión del contrato cuenta en `omitidas` los retiros cancelados por el umbral: el resultado real (y correcto según el contrato) es **7** (4035, 4036 + las 5 de IS1). Conviene corregir el README.
- **O5-3 (media; diseño) — CORREGIDA en el informe (ver "Regresión"): la API no deja huérfanos; solo un borrado directo por SQL.** un vínculo huérfano (entidad borrada; `VinculosExternos` no tiene FK) deja la entidad externa omitida con `VINCULO_INVALIDO` en todas las sincronizaciones siguientes. Además del borrado por SQL, puede producirse por la propia API: un estudiante creado por la sincronización cuyas únicas inscripciones estén inactivas no tiene matrículas, así que `DELETE /api/estudiantes/{id}` lo permite y deja el vínculo (no se probó por la API). Se sugiere borrar los vínculos del proveedor al eliminar una entidad, o documentar el procedimiento de recuperación.
- **O5-4 (baja):** cuando una ejecución obtiene el bloqueo, marca como `INTERRUMPIDA` a las que estaban en curso a la vez (aún validando). En la concurrencia, algunos 409 quedan registrados como "Interrumpida" aunque no se interrumpió nada. Es lo que dice el contrato (regla 7 y "Momento de la validación"), pero el texto puede confundir al leer la bitácora.
- **O5-5 (informativa):** en el CRUD simultáneo natural se observaron los **tres** desenlaces posibles: la sincronización crea y el CRUD da 409; el CRUD gana y la sincronización vincula (`4|1|10|0`); y `Fallida` `CONFLICTO_CONCURRENTE` con rollback total (3 de 18 rondas en las repeticiones finales). Además, el camino de `CONFLICTO_CONCURRENTE` se verifica de forma determinista con el interceptor `InsercionConcurrente`.
- **O5-8 (media; para el coordinador) — RESUELTA (línea base dinámica, ver "Regresión"):** las E2E de la Fase 5 exigen el estado previo a cualquier sincronización (Id máximos 3/10/22/13 y 0 bitácoras) y, si no se cumple, **fallan sin escribir nada** (no borran datos que no puedan distinguir de una sincronización real). Después de la sincronización real que dejará los datos demo de Canvas, esas 25 E2E fallarán en la precondición. Hay que decidir antes de la Fase 6: ejecutarlas antes de sincronizar, o pedir a QA que las adapte (por ejemplo, a una línea base dinámica con los resultados de la "2.ª sincronización").
- **O5-9 (entorno):** durante la primera ejecución de la suite completa, SQL Server se **estancó** varios minutos por falta de memoria del equipo (memoria física libre 650–840 MB; `sqlservr` con 136 MB en memoria y 759 MB paginados; hasta el inicio de sesión de `sqlcmd` agotó el tiempo). Es el mismo fenómeno de la Fase 4 (parte B), "Fallo intermitente". Consecuencias, todas de entorno y ya analizadas:
  - 8 E2E de Canvas fallaron por tiempo agotado (una tardó 11 min) y, al retener la colección E2E el bloqueo entre procesos más de 10 min, las 182 de DatabaseTests fallaron al no obtenerlo;
  - 3 E2E de la Fase 3 (`NoQuedanUsuariosQa`, `Contrasenas_…`, `Admin_Usuarios_…`) fallaron en cascada por un usuario [QA] cuya limpieza agotó el tiempo; el fixture lo borró al final;
  - quedó **1 fila** en `integracion.Sincronizaciones` (Id 332, `Fallida` `ERROR_INESPERADO`, 40 s): la sincronización falló por el tiempo agotado **sin aplicar nada** (comportamiento correcto) y su limpieza no pudo ejecutarse. Se borró a mano (dato de la prueba). Los datos académicos quedaron intactos.
  - Medidas en las pruebas: la limpieza de Canvas reintenta hasta 4 veces (es una sola transacción) y la de usuarios se intenta aunque falle la de Canvas; al empezar, cada E2E borra los usuarios [QA] restantes. Los datos de Canvas restantes **no** se borran automáticamente (ver O5-8): la prueba falla sin escribir.
- **O5-6 (informativa):** las E2E consumen valores de identidad. Los Id de la sincronización real del coordinador no empezarán en 4/11/23/14 ni la bitácora en 1 (hoy `IDENT_CURRENT`: Asignaturas 1739, Estudiantes 3210, Matriculas 1847, VinculosExternos 1565, Sincronizaciones 331). La huella no incluye la identidad, así que sigue idéntica. No se reinició la identidad (requeriría `DBCC CHECKIDENT`, fuera de lo autorizado).
- **O5-7 (informativa):** la longitud del periodo se valida sobre el texto sin recortar (`" 2026-III"` cuenta el espacio), igual que el `[MaxLength(20)]` de la API. Es coherente.

## Integridad final
Verificación tras la última suite (solo lectura):
- `huella-datos.sql`: **idéntica** a la tomada antes de empezar (las 13 tablas + TokensRevocados).
- `integracion.Sincronizaciones`: **0 filas**. `DEMO-IS1`: 0. Estudiantes `DEMO-1xxx`: 0. `VinculosExternos`: **13**. Usuarios, asignaturas y estudiantes [QA]: 0. Las 22 matrículas demo: `Activa`. Modelo de recuperación: `FULL` (sin cambios).
- Carpetas temporales `qa-canvas-*` en la salida de las pruebas: 0.
- **Limpiezas manuales** (datos de mis pruebas, con los mismos filtros que la limpieza automática):
  - la fila 332 de la bitácora que dejó la ejecución interrumpida por el límite de uso;
  - los restos de una sincronización de prueba (asignatura, 5 estudiantes, 11 matrículas, 17 vínculos y 2 bitácoras) que dejó la suite 2 cuando la limpieza agotó sus reintentos durante el estancamiento.

  En ambos casos, la huella volvió a ser idéntica.
- Los valores de identidad avanzaron (O5-6); la huella no los incluye.

---

## Regresión (2026-11-12): correcciones de backend-dev e integration-specialist

Restricciones respetadas: no se modificó código de producción ni datos del simulador, y no se hicieron commits. Los temporales (instantánea extendida de QA, logs y muestreos de memoria) están solo en `C:\Proyectos\AulaCheck\.tools`. AulaCheckDB es la única base.

### Cambios cubiertos y resultado
| Cambio | Cómo se probó (determinista) | Resultado |
|---|---|---|
| 1a. `CerrarAsync` y `MarcarInterrumpidasAsync` con UPDATE condicional (`WHERE Resultado = N'EnCurso'`); la entidad deja de rastrearse | E2E `Bitacora_CierresCondicionales_UnCierreNoPisaAOtro`, con el repositorio real resuelto por DI: el 1.er cierre gana y los siguientes devuelven `false` sin cambiar nada; **10 cierres simultáneos → exactamente 1 afecta a la fila** y queda su detalle; fin anterior al inicio → fin = inicio (calculado en SQL); detalle recortado; una entidad rastreada con valores viejos queda `Detached` y un `SaveChanges` posterior **no reescribe la fila**; `MarcarInterrumpidas` solo cierra las `EnCurso` y no pisa las cerradas; `EnCurso` → `ArgumentOutOfRangeException`; `Fallida` sin detalle → `ArgumentException` | OK |
| 1b. Cierre `Exitosa` = `false` → se revierte todo, la bitácora queda `Fallida` y se responde 409 | Unit (fakes con "transacción" en memoria) e integración con fakes: otra "petición" cierra la fila antes del cierre `Exitosa`. E2E con el interceptor `CierreDeOtraPeticion`, que justo antes del UPDATE `Exitosa` cierra la fila por OTRA conexión, en los dos estados de la base | 409; huella académica y de vínculos **idéntica**; solo +1 bitácora; la fila conserva el detalle de la otra petición (no se pisa, ni siquiera con `SINCRONIZACION_EN_CURSO`); log 3003, sin 3004 ni 3008. OK |
| 1c. Bloqueo obtenido y `Valor` nulo → se relee la bitácora: `Exitosa` → 201 con su detalle y log 3008; `Fallida` → 409 | Fakes: `EjecucionExclusivaEnMemoria.SimularReintentoTrasCommit` repite el trabajo después de un COMMIT, como la estrategia de reintentos cuando falla el acuse; la 2.ª pasada no aplica nada | 201 `Exitosa` con el resumen del intento confirmado, el aplicador llamado una sola vez y el log 3008. Con la bitácora marcada `Fallida` antes del trabajo: 409 sin 3008. OK |
| 1d. `GuardarAsync`: 547 de FK → `CONFLICTO_CONCURRENTE`; 547 de CHECK → `ERROR_INESPERADO` sin detalles | E2E con el interceptor `Violacion547`: antes del guardado académico, una matrícula nueva apunta a una asignatura inexistente (FK) o recibe un estado no válido (CHECK `CK_Matriculas_Estado`), en los dos estados | FK → `Fallida` `CONFLICTO_CONCURRENTE` (log 3005); CHECK → `Fallida` `ERROR_INESPERADO` (log 3006). Ni la respuesta ni los logs del servicio contienen `CK_`, `FK_`, `547`, `Matriculas` ni el valor. Rollback total. OK |
| Invariante "nunca se confirman cambios académicos con una bitácora que no sea `Exitosa`" | Unit `Invariante_…`, que recorre 6 caminos (normal, conflicto, error, bloqueo ocupado, cierre rechazado y reintento tras COMMIT); además, todas las E2E de fallo comprueban la huella | Se cumple en todos. OK |
| El cierre `Exitosa` ya no pasa por `SaveChanges` | El fallo en el cierre se provoca ahora con un `DbCommandInterceptor` (`FalloEnCierreExitosa`) sobre el UPDATE | `Fallida` `ERROR_INESPERADO` y rollback total. OK |
| 2. D5-1: `conflicto-identidad` con 5/14/32 | Unit (validador, proveedor y planificador) y E2E | Base sembrada: `Exitosa` `1|0|3|1 / 5|0|8|1 / 11|0|0|18|3`, con `DOCENTE_NO_ENCONTRADO`, `CONFLICTO_IDENTIDAD` (3006) y `DIFERENCIA_DATOS` (2010). Después del periodo por defecto (o con la base ya sincronizada): `0|0|4|1 / 0|0|13|1 / 0|0|0|29|3`. Los estudiantes demo 3 y 4 no cambian (checksum), no hay duplicados de su cuenta ni de su correo y no se retira nada. **D5-1 cerrado.** |
| 2. O5-2: `retiro-masivo` | Unit y E2E | `0|0|4|1 / 0|0|15|0 / 0|0|4|25|7`; repetido, `0|0|0|28|7` sin cambios en la huella; el periodo por defecto reactiva las 4. **O5-2 cerrada.** |
| 3. O5-3: `DELETE` por la API | E2E `DeletePorLaApi_EntidadesConVinculoExterno_409_NoDejaHuerfanos`: un estudiante y una asignatura creados por la sincronización, sin matrículas (su única dependencia es el vínculo) | `DELETE /api/estudiantes/{id}` y `DELETE /api/asignaturas/{id}` → **409** "…porque tiene vínculos con fuentes externas. Desactívelo/Desactívela en su lugar."; nada se borra; la sincronización siguiente no da `VINCULO_INVALIDO`. **Corrijo O5-3:** la API NO deja vínculos huérfanos. Solo un borrado directo por SQL los produce, y entonces el tratamiento es `VINCULO_INVALIDO` permanente, sin 500 ni duplicados (probado en los dos estados). Queda como recomendación documentar la recuperación (borrar el vínculo a mano). |
| 4. O5-8: línea base dinámica | Ver más abajo | **O5-8 resuelta.** |

### Línea base dinámica (O5-8)
- Cada E2E toma su línea base:
  - Id máximos de Asignaturas, Estudiantes, Matriculas, VinculosExternos y Sincronizaciones;
  - filas de la bitácora;
  - estado de TODAS las matrículas existentes;
  - huella de `huella-datos.sql`.
- Solo admite dos estados: **recién sembrado** (13 vínculos, ninguno de matrícula) o **2026-III ya sincronizado** (DEMO-IS1, DEMO-1001…1005 y las 11 matrículas vinculados). En otro estado, o si hay una bitácora `EnCurso` o restos de QA, **falla sin escribir nada**.
- La limpieza borra **solo lo que tenga un Id mayor** que la línea base, en una transacción y en el orden obligatorio, y restaura los estados de las matrículas existentes.
  - Si alguna tabla tuviera más de 300 filas nuevas, aborta sin borrar nada.
  - Reintenta hasta 4 veces ante tiempos agotados.
  - Al final exige la huella idéntica.
- Las expectativas dependen del estado. Ejemplo: la 1.ª sincronización da `1|0|3|1 / 5|0|10|0 / 11|0|0|23|2` en la base sembrada y `0|0|4|1 / 0|0|15|0 / 0|0|0|34|2` en la sincronizada.
- **Estado sincronizado simulado:** cada prueba relevante se ejecuta dos veces (`simularSincronizado` = false/true). Con `true` sobre la base sembrada:
  1. se sincroniza primero el periodo por defecto, que hace de "sincronización real";
  2. se toma una línea base interior;
  3. se ejecuta el cuerpo;
  4. se comprueba que la limpieza interior deja **intactos** los datos de esa sincronización (huella interior idéntica);
  5. la limpieza exterior lo deja todo como estaba.

  Así se demuestra que la limpieza nunca borra datos de una sincronización real anterior.
- **Instantánea extendida de QA**, generada en `.tools/qa-canvas-<guid>` y borrada al terminar: el periodo por defecto más 2 cursos (`QAC-CANVAS1/2`), 2 estudiantes (`QAC-0001/2`) y 3 inscripciones.
  - Sirve para que las pruebas de concurrencia, rollback, 547, cierre rechazado, huérfano y DELETE **creen filas propias también en la base ya sincronizada**.
  - Los códigos `QAC-` no coinciden con los filtros de limpieza [QA] de la Fase 4 (que no borran vínculos).
- Las carpetas temporales de las pruebas unitarias del proveedor también se crean ahora en `.tools` (`CarpetaTemporalQa`), no en la carpeta de salida.

### Totales
| Proyecto | Antes de la regresión | Ahora | Nuevas |
|---|---|---|---|
| AulaCheck.UnitTests | 676 | **682** | +6 (cierre rechazado, cierre de otra petición, reintento tras COMMIT, valor nulo con `Fallida`, invariante, conflicto-identidad después del periodo por defecto) |
| AulaCheck.DatabaseTests | 182 | **182** | 0 |
| AulaCheck.IntegrationTests | 617 | **642** | +25 (fakes 39 → 41; E2E de Canvas 25 → 48, con las variantes de estado sincronizado y los casos nuevos) |
| **Total** | 1475 | **1506** | **+31** |

Compilación Release: **0 advertencias, 0 errores**.

| Ejecución | Unit | Database | Integration | Memoria física libre |
|---|---|---|---|---|
| E2E de Canvas + fakes, ronda 1 | – | – | 89/89 (40 s) | 1669 → 1700 MB |
| Ronda 2 | – | – | 89/89 (40 s) | 1648 MB |
| Ronda 3 | – | – | 89/89 (43 s) | 1704 MB |
| **Suite completa** (`test backend\AulaCheck.sln -c Release --no-build`) | 682/682 | 0/182 | 636/642 (11 min) | antes 1586, mínimo **498**, después 1792 MB |
| DatabaseTests por separado | – | **182/182** (5 s) | – | 1862 MB |
| IntegrationTests por separado | – | – | **642/642** (42 s) | antes 1796, mínimo 1228, después 1897 MB |

### Fallos de la suite completa, con su causa analizada
Ninguno está sin analizar y **ninguno es de la Fase 5**: las 48 E2E de Canvas y las 41 con fakes pasaron dentro de la suite.
- **3 E2E de la Fase 4** (`GestionAcademicaE2ETests`: `Concurrencia_DiezAltasDeLaMismaAsignatura…` 3 min 45 s, `Concurrencia_DiezAltasDelMismoEstudiante…` 4 min 42 s y `Docentes_ListaReal…` 1 min 30 s).
  - Errores: "Operación no válida; se ha terminado la conexión" y "Login esperado 200, obtenido 500" por tiempo agotado de SQL Server.
  - Muestreo de memoria cada 5 s (`.tools\qa-f5-mem.csv`): memoria física libre del equipo entre **498 y 830 MB**; `sqlservr` con **137–252 MB en memoria de ~750 MB** (paginado); proceso de pruebas estable en ~613 MB.
  - Es el mismo estancamiento de SQL Server por falta de memoria de O5-9 y del "Fallo intermitente" de la Fase 4 (parte B).
- **3 E2E de la Fase 3** (`AulaCheckDbE2ETests.NoQuedanUsuariosQa`, `Contrasenas_…`, `Admin_Usuarios_…`): fallaron en cascada por un usuario [QA] cuya limpieza agotó el tiempo en el fallo anterior. El fixture lo borró al final.
- **182 de DatabaseTests:** no obtuvieron en 10 min el bloqueo entre procesos (`aulacheckdb-pruebas.lock`), que retenía la colección E2E ralentizada por los estancamientos. No llegaron a ejecutarse.
- **Comprobación:** al ejecutar por separado los proyectos afectados, con 1,2–1,9 GB libres, todo queda en verde: DatabaseTests **182/182** e IntegrationTests **642/642**. El verde de la suite completa en una sola corrida depende de la memoria disponible del equipo. Se recomienda ejecutarla con más de 2 GB libres (cerrando aplicaciones del usuario solo si él lo decide).

### Desenlaces de concurrencia (3 rondas × 2 estados por ejecución, 3 ejecuciones)
- **8 POST simultáneos:** en las 18 rondas, exactamente 1 aplica (`Exitosa` con la 1.ª) y el resto da 409 o termina `Exitosa` sin cambios después. Nunca hubo un 500 ni duplicados: las filas nuevas coinciden con las de UNA sincronización según su resumen. Ninguna bitácora quedó `EnCurso`.
- **CRUD simultáneo** (cuenta `QAC-0001`): siempre consistente. Hubo dos desenlaces:
  - la sincronización **vincula** al estudiante creado por el CRUD (`…|1|…`), en la mayoría de las rondas;
  - `Fallida` `CONFLICTO_CONCURRENTE` con rollback total (solo queda el estudiante del CRUD), en 7 de las 36 rondas.

  El desenlace "la sincronización crea y el CRUD da 409" ya se había observado en la ronda anterior.

### Estado de los defectos y observaciones
| Id | Estado |
|---|---|
| D5-1 (`conflicto-identidad`) | **Cerrado** (integration-specialist). Verificado en unit y E2E, en los dos estados. |
| O5-2 (README de `retiro-masivo`) | **Cerrada.** |
| O5-3 (huérfanos) | **Corregida en el informe:** la API responde 409 y no deja huérfanos. Por SQL directo: `VINCULO_INVALIDO` permanente y consistente. Recomendación: documentar la recuperación. |
| O5-4 (texto "Interrumpida" en ejecuciones concurrentes) | Abierta (informativa; es lo que dice el contrato). |
| O5-6 (identidades consumidas) | Abierta (informativa). |
| O5-8 (E2E y la base sincronizada) | **Resuelta** con la línea base dinámica. |
| O5-9 (estancamientos por memoria) | Abierta (entorno). Documentada con evidencia; los proyectos afectados quedan en verde por separado. |
| Cambios 1a–1d de backend-dev | **Verificados**, sin defectos nuevos. |

### Integridad final
Tras la última ejecución:
- `huella-datos.sql`: **idéntica** a la inicial;
- **0 filas** en `integracion.Sincronizaciones`;
- 3 asignaturas, 10 estudiantes, 22 matrículas activas, 13 vínculos, 11 usuarios, 0 TokensRevocados;
- **0 datos [QA]** (usuarios, asignaturas y estudiantes);
- modelo de recuperación `FULL`;
- 0 carpetas `qa-canvas-*` en `.tools`.

En esta ronda no hizo falta ninguna limpieza manual. Los logs y muestreos de esta regresión están en `.tools\qa-f5-*`.

---

## Nota (2026-11-12): DatabaseTests después de la sincronización real de 2026-III
El coordinador sincronizó 2026-III (decisión 5): 4 asignaturas, 15 estudiantes, 33 matrículas, 30 vínculos, 3 bitácoras (1699 `Fallida`, 1700 y 1701 `Exitosa`) y 11 usuarios. En ese estado fallaban 3 de las 182 pruebas de DatabaseTests porque esperaban los conteos exactos de la siembra.

- **Nuevo** `Infraestructura/DatosCanvasImportados.cs`: detecta los dos estados válidos (sembrado o 2026-III sincronizado) por claves naturales, no por Id.
  - En el estado sincronizado exige que lo importado sea exactamente lo de 2026-III: DEMO-IS1, DEMO-1001…1005 sin usuario y 11 vínculos Matricula.
  - Cada fila importada debe tener su vínculo `CanvasSimulator` (`SIM-CANVAS-…`), y cada matrícula vinculada debe corresponder a datos importados.
  - Debe haber al menos una sincronización `Exitosa` en la bitácora.
- `SeguridadYDatosDemoTests.Estudiantes_SonDemoIdentificados`: separa los 10 de la siembra (siguen exigiéndose 10, 2 sin usuario) de los importados (0 o 5, sin usuario y vinculados). Todos siguen exigiendo el prefijo, el dominio y la cuenta `DEMO-`.
- `IndiceFiltradoYReingresosTests.Estudiantes_DosSinUsuario_SePermiten`: espera 2 + importados antes y 4 + importados después de insertar los 2 nuevos. Sigue probando que el índice filtrado admite varios `NULL`.
- `AislamientoTests.LosConteosInicialesSonLosDeLosDatosDemo`:
  - conteos por estado: 10/3/22/13 o 15/4/33/30; el resto de las tablas no cambia;
  - la bitácora: 0 filas en el estado sembrado, o ≥ 1 en el sincronizado, todas `CanvasSimulator` y cerradas (crece con cada sincronización real).
- **Nuevo** `DatosCanvasImportadosTests` (3 pruebas):
  - detección del estado actual;
  - la rama "sembrado" se prueba también con la base sincronizada, quitando lo importado DENTRO de la transacción de la prueba (rollback; nunca se confirma);
  - un estudiante importado sin su vínculo se rechaza.
- **Revisión de otras dependencias de conteos exactos:**
  - Las E2E de las Fases 3 y 4 (mis asignaturas y mis matrículas, listados, huella no [QA]) comparan con la base de forma dinámica, y las de Canvas usan la línea base dinámica.
  - `DocentesYAsignaturas_SonDemoIdentificados` pasa porque DEMO-IS1 sigue las convenciones demo (`DEMO-`, `[DEMO] `, sección `DEMO`). Es intencional, no casual: el simulador usa esas convenciones.
  - No se encontraron otras.
- **Resultados en Release, por separado:**
  - DatabaseTests **185/185** (182 + 3);
  - IntegrationTests **642/642** (48 s);
  - compilación con 0 advertencias;
  - UnitTests no se tocó (682/682 en la ejecución anterior).
- **Integridad:** 4/15/33/30/3/11, con vínculos 4 Asignatura, 15 Estudiante y 11 Matricula; bitácoras 1699–1701; 0 TokensRevocados; 0 datos [QA]; 22 + 11 matrículas activas. No se borró ningún dato de la sincronización real.
