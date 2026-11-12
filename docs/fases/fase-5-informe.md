# Fase 5 – Simulador Canvas, adaptador y sincronización (informe técnico)

**Fecha:** 12-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) (Fase 5 y sus precisiones) · **QA:** [fase-5-resultados](../qa/fase-5-resultados.md) · **Datos del simulador:** [simulators/data/canvas/README.md](../../simulators/data/canvas/README.md) · **Vínculos huérfanos:** [canvas-vinculos-huerfanos.md](../integracion/canvas-vinculos-huerfanos.md)

**Alcance según `docs/plan-desarrollo.md`:** "Simulador Canvas, adaptador y sincronización", verificado con "Sincronización idempotente".

> **Canvas es SIMULADO.** Los datos son JSON ficticios leídos por `SimulatedCanvasProvider` (`CanvasSimulator`). No existe ninguna conexión con Canvas real, y el motor de sincronización solo depende del puerto `ICanvasProvider`.

## Decisiones del usuario aplicadas
1. **Solo el Administrador** ejecuta y consulta la sincronización. Docente y Estudiante reciben 403.
2. **Docentes:** los cursos se asocian solo a docentes existentes, por correo. Sin coincidencia, el curso se omite con `DOCENTE_NO_ENCONTRADO` y no se crean cuentas.
3. **Matrículas manuales:** solo se retiran las matrículas administradas por la sincronización (vínculo `Matricula`). Las manuales no se tocan nunca.
4. **Estudiantes existentes:** se vinculan por identificadores únicos (vínculo, número de cuenta o correo) sin duplicarlos ni sobrescribirlos. Las diferencias se informan como `DIFERENCIA_DATOS`.
5. **Los datos ficticios importados permanecen** en AulaCheckDB para las demostraciones. Se identifican como simulados por sus vínculos `CanvasSimulator`, el prefijo `[DEMO]` y el dominio `@demo.aulacheck.test`.

## Arquitectura
| Capa | Componentes |
|---|---|
| Application | Puerto `ICanvasProvider` y su modelo neutral (`InstantaneaCanvas`…); `ValidadorInstantanea` y `PlanificadorSincronizacion` (lógica pura); `SincronizacionCanvasService`; `ConsultaSincronizacionesService` |
| Integrations | `SimulatedCanvasProvider` (JSON tipo Canvas), `CanvasDataPathResolver` (protección contra la navegación de rutas), comprobación de arranque que no bloquea la API |
| Infrastructure | Bitácora con cierre condicional, lector del estado local en bloque, aplicador del plan, `EjecucionExclusivaSqlServer` (transacción + `sp_getapplock` `AulaCheck:CanvasSync`, sin espera) |
| Api | `IntegracionesCanvasController` |

Controles de seguridad del proceso:
- **Idempotencia:** el plan compara con el estado local y los vínculos externos.
- **Concurrencia:** bloqueo de aplicación exclusivo. Una segunda ejecución recibe 409 y queda registrada.
- **Transacción única:** si falla cualquier guardado, la base queda como estaba (sin cambios parciales).
- **Protección ante datos incompletos:** se aborta sin cambios si el manifiesto no está completo, los totales no coinciden, el JSON no se puede leer, el periodo no coincide, no hay cursos, o hay IDs o claves duplicadas o referencias rotas.
- **Umbral de retiro masivo:** si los retiros superan el 50 % de las matrículas administradas de un curso (mínimo 2), el retiro de ese curso se bloquea con `RETIRO_MASIVO_BLOQUEADO`.
- **Bitácora** en `integracion.Sincronizaciones`, con el detalle JSON `{periodo, resumen, errores, advertencias}`, sin datos personales.

## Endpoints (solo Administrador)
| Endpoint | Respuesta |
|---|---|
| `POST /api/integraciones/canvas/sincronizaciones` `{periodo}` | 201 + `Location` + `SincronizacionDto` (también si queda `Fallida`) · 400 · 409 si ya hay otra en curso |
| `GET /api/integraciones/canvas/sincronizaciones` | 200 paginado, de la más reciente a la más antigua |
| `GET /api/integraciones/canvas/sincronizaciones/{id}` | 200 · 404 |

## Migraciones
**Ninguna.** Se usan `integracion.VinculosExternos` (TipoEntidad `Asignatura`, `Estudiante` y `Matricula`) e `integracion.Sincronizaciones`, que existen desde la Fase 2. sql-specialist confirmó que no hace falta ningún cambio de esquema.

## Datos del simulador
- **Periodo 2026-III:** 5 cursos, 15 estudiantes y 36 inscripciones.
  - Reconoce los 3 cursos y los 10 estudiantes demo por sus vínculos.
  - Agrega `DEMO-IS1` (docente02) y 5 estudiantes `DEMO-1001..1005`.
  - Incluye casos intencionales: `DEMO-SO1` con un docente inexistente, una diferencia de nombre y una inscripción inactiva.
- **9 escenarios de error:** incompleto, totales incorrectos, JSON inválido, periodo distinto, sin cursos, IDs duplicados, referencia inexistente, conflicto de identidad y retiro masivo.

## Defectos y observaciones
| Id | Descripción | Estado |
|---|---|---|
| D5-1 | El escenario `conflicto-identidad` repetía una cuenta y un correo dentro de la instantánea y abortaba con `CLAVE_DUPLICADA` antes de llegar al conflicto | Corregido (datos del escenario). Regresión en verde |
| O5-2 | El README de `retiro-masivo` declaraba mal las `omitidas` (2 en vez de 7) | Corregido |
| O5-3 | Un vínculo huérfano deja la entidad omitida para siempre | La API no lo permite (DELETE con vínculo → 409; verificado). Solo puede ocurrir con un borrado por SQL. Se documentó el diagnóstico y la recuperación manual |
| O5-8 | Las E2E exigían una base nunca sincronizada, lo que chocaba con la decisión 5 | Resuelto: línea base dinámica y limpieza solo de lo que crea cada prueba |
| O5-8b | 3 DatabaseTests de la Fase 2 esperaban los conteos exactos de la siembra | Adaptadas al estado sincronizado (ver Pruebas) |
| O5-4, O5-6 | Texto "Interrumpida" en las ejecuciones concurrentes; identidades consumidas por las pruebas (los Id de la bitácora empiezan en 1699) | Informativas |
| O5-9 | Con poca memoria libre (< 1 GB), SQL Server pagina a disco y la suite completa sufre tiempos de espera | De entorno, documentada con evidencia. No es un defecto de producción |

**Recomendaciones de sql-specialist aplicadas por backend-dev:**
- cierre condicional de la bitácora (`WHERE Resultado = 'EnCurso'`), con rollback si el cierre `Exitosa` no se aplica;
- relectura de la bitácora antes de responder 409;
- separación de los errores 547 de clave foránea y de CHECK.

## Agentes
| Agente | Trabajo |
|---|---|
| Arquitecto | Alcance, contrato y precisiones; líneas base; revisión; decisiones de conteo y de la línea base de QA; verificación en vivo con la sincronización real; integridad; informe; commit |
| backend-dev | Puerto, validador, planificador, servicio, repositorios, controlador; recomendaciones de sql-specialist |
| integration-specialist | Simulador, resolución segura de rutas, datos 2026-III, 9 escenarios, D5-1, O5-2 y guía de vínculos huérfanos |
| sql-specialist | Revisión de consultas, bloqueo, transacción e índices; confirmó que no hacía falta migración; 3 recomendaciones |
| qa-tester | Pruebas unitarias, de API con fakes y E2E contra AulaCheckDB: idempotencia, concurrencia, transacción, escenarios, permisos y logs; regresión; adaptación a la línea base dinámica |

## Pruebas
- **Suite completa en una sola corrida:** **1509/1509** en 71 s, con 1,9 GB de memoria libre y la base ya sincronizada:
  - 682 unitarias;
  - 185 de base de datos;
  - 642 de integración y E2E.
  Compilación Release con 0 advertencias.
- **Pruebas nuevas en la fase:** +298 (eran 1211).
  - Unitarias: validador, planificador, umbral, simulador (incluidas las rutas maliciosas) y servicio con fakes.
  - API con fakes: permisos, validación y logs sin datos personales.
  - E2E contra AulaCheckDB:
    - 1.ª, 2.ª y 3.ª sincronización;
    - 8 POST simultáneos (siempre 1 × 201 y 7 × 409, sin duplicados);
    - CRUD concurrente;
    - fallos forzados en cada guardado (rollback total);
    - los 9 escenarios;
    - bitácora interrumpida;
    - cierre condicional;
    - errores 547;
    - vínculo huérfano.
- **Las E2E de Canvas funcionan en los dos estados válidos** (sembrado puro y 2026-III ya sincronizado): 89/89 contra la base real después de la sincronización. Las 3 DatabaseTests de la Fase 2 que exigían los conteos de la siembra separan ahora los datos sembrados de los importados, y verifican que estos estén identificados como simulados.
- **Corridas anteriores de QA:** la suite completa tardó entre 26 y 45 min, con tiempos de espera, cuando la memoria libre bajó a 500–830 MB (O5-9). Con memoria suficiente pasa entera en verde.

## Verificación en vivo del coordinador
API real en el puerto 5250, que estaba libre (comprobado antes del arranque), y sincronización **real** del periodo 2026-III:
- **Permisos:** sin token → 401; Docente y Estudiante → 403 en POST y GET. No se escribió nada.
- **1.ª sincronización:** 201 + Location, `Exitosa`.
  - Resumen: cursos `1|0|3|1`, estudiantes `5|0|10|0` y matrículas `11|0|0|23|2`.
  - Error `DOCENTE_NO_ENCONTRADO` y advertencia `DIFERENCIA_DATOS`.
  - La respuesta no contiene correos ni números de cuenta.
- **2.ª sincronización (idempotencia):** `Exitosa` con `0|0|4|1 / 0|0|15|0 / 0|0|0|34|2`. La huella de asignaturas, estudiantes, matrículas y vínculos es **idéntica** antes y después.
- **Consultas:** GET por Location (mismo resumen), lista paginada e id inexistente (404). Ninguna bitácora queda `EnCurso`.
- **Datos importados:** los estudiantes `DEMO-1001..1005` son visibles en la gestión académica, y docente02 ve `DEMO-IS1`.
- **Periodo `..\..\x`:** 201 `Fallida` con `LECTURA_FALLIDA` y sin rutas en la respuesta, según el contrato (la API exige solo longitud; el simulador valida el formato). Precisión agregada al contrato.
- **Filas preexistentes** (Id ≤ máximo antes de la fase, y todos los usuarios): huella **sin cambios**.

**Estado final de AulaCheckDB:**
- 4 asignaturas, 15 estudiantes, 33 matrículas activas, 11 usuarios y 0 TokensRevocados.
- 30 vínculos `CanvasSimulator`: 4 Asignatura, 15 Estudiante y 11 Matricula.
- 3 bitácoras: 1 `Fallida` de la prueba de periodo y 2 `Exitosa`.
- 0 datos [QA]. Modo de recuperación FULL y las 3 migraciones de siempre.

## Integridad y aislamiento
- **PRUEBAS:** objetos, **6 filas** y archivos sin cambios.
- **SQL Server:** bases, logins, configuración y servicios sin cambios (comparado con la huella previa a la fase).
- **Estado global:** las 13 comprobaciones sin cambios (PATH, variables, certificados, SDK del sistema, Git, NuGet, Flutter, proyectos, servicios SQL, emulador y URL ACL).
- No quedan procesos de AulaCheck en ejecución ni secretos versionables.
- **Incidencias menores:**
  - En una ronda anterior, agentes guardaron scripts temporales en el scratchpad de la sesión, fuera del proyecto (archivos propios de la sesión, sin efecto en otros proyectos). Después se les indicó usar `.tools`.
  - QA borró a mano 2 restos de sus propias ejecuciones (una bitácora de la ejecución cortada por el límite de uso y una sincronización de prueba cuya limpieza agotó el tiempo), con los mismos filtros que su limpieza automática. La huella volvió a ser idéntica.

## Pendiente de decisión del usuario
- La mitigación de enumeración de cuentas (ADR 0003, sección 2).
- Las cuentas de usuario para los estudiantes importados (hoy se importan sin cuenta).
- El entorno: con menos de ~1 GB de memoria libre, la suite completa sufre tiempos de espera de SQL Server. Con ~1,9 GB pasó entera en 71 s.
