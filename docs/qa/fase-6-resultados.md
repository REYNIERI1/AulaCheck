# Fase 6 – Resultados de QA: sesiones de clase, reglas, recurrencia, parámetros y auditoría

Fecha: 2026-11-12. Fuente de verdad: `docs/contrato-api.md`, sección "Fase 6", incluidas las "Precisiones (revisadas después de la implementación)" y la "Matriz de permisos (Fase 6)". Código bajo prueba: el árbol de trabajo sin commit sobre `0cccbaf` (tag `fase-5`).

## Resumen

| Proyecto | Antes (línea base de la fase) | Después | Resultado final |
|---|---|---|---|
| AulaCheck.UnitTests | 682 (2 fallos esperados por el dominio nuevo) | **755** | 755/755 en verde |
| AulaCheck.DatabaseTests | 185 (4 fallos esperados por la migración) | **236** | 236/236 en verde |
| AulaCheck.IntegrationTests | 642 (1 fallo esperado por el DTO ampliado) | **749** | 749/749 en verde |
| **Total** | 1509 (7 fallos, todos por cambios de la Fase 6) | **1740** (+231) | **1740/1740** |

- Compilación `Release`: 0 advertencias, 0 errores.
- **Defectos:** 1 (D6-1, media) — **corregido y verificado** en la regresión. **Observaciones:** 6 (ninguna bloqueante; O6-1 cerrada; O6-2, O6-3 y O6-4 pasaron a ser precisiones del contrato).
- **Integridad:** `huella-datos.sql` **idéntica** a la inicial; 0 filas en `AuditoriaSesiones`; solo las 2 sesiones demo; 0 datos [QA].

## Entorno y método

- SDK .NET 10 local (`scripts\dotnet.ps1`), configuración `Release`. La API se hospedó solo en memoria (TestServer); no se abrió ningún puerto ni se usó ningún emulador.
- Única base: **AulaCheckDB**. No se crearon bases ni se cambió configuración global. Temporales solo en `.tools\` (`qa-f6-*`).
- **Reloj falso** (`RelojFalso`) inyectado SOLO en `SesionesClaseService` (la emisión y validación de JWT siguen con la hora real). Sin fijar, devuelve la hora real; las pruebas de ventana, de fechas reales y de auditoría lo fijan.
- **Datos de prueba:** asignaturas `QA-…` de la sección `QA` (docente01/docente02 demo), usuarios y fichas temporales [QA], sesiones con título `[QA] …` y fechas desde 2030 (una semana aleatoria por prueba, 2030–2045). La prueba de compatibilidad crea sesiones [QA] en DEMO-IS1 (2846, docente02).
- **Línea base dinámica de sesiones** (`LineaBaseSesiones`): Id máximos de `SesionesClase` y `AuditoriaSesiones`, filas de la auditoría y huella completa (todas las columnas, incluidas las de la Fase 6) de sesiones, asignaturas no [QA] y auditoría. La limpieza, en una transacción con `SET QUOTED_IDENTIFIER ON` y `ANSI_NULLS ON`, borra en el orden de las FK (AuditoriaSesiones → SesionesClase) solo lo que supera la línea base, aborta si hay más de 1000 sesiones nuevas y después se exige la huella idéntica. La prueba de Canvas usa además la línea base dinámica de la Fase 5 (`CanvasE2E`).
- Las E2E comparten la colección `ColeccionE2E` (bloqueo entre procesos con DatabaseTests y ejecución en serie). Su fixture cuenta ahora las **15** tablas.
- Memoria: medida antes de cada suite y muestreada cada 5 s durante IntegrationTests (`.tools\qa-f6-mem.csv`).

## Archivos

Nuevos:
- `backend/tests/AulaCheck.UnitTests/Sesiones/GeneradorRecurrenciaTests.cs` – recurrencia pura (Tegucigalpa y una zona con horario de verano).
- `backend/tests/AulaCheck.UnitTests/Sesiones/ConflictosHorarioTests.cs` – solapamientos tabulados `[inicio, fin)` y mensaje del 409.
- `backend/tests/AulaCheck.UnitTests/Sesiones/SesionesFase6DominioTests.cs` – `Reprogramar`, `Cancelar`, `AuditoriaSesion`, parámetros de `Asignatura`, JSON de `DetalleAuditoriaSesion`, `SesionesOptions`.
- `backend/tests/AulaCheck.DatabaseTests/SesionesFase6Tests.cs` – estructura, defaults, índice filtrado (2601), `QUOTED_IDENTIFIER`, CHECK y FK, repositorio real.
- `backend/tests/AulaCheck.IntegrationTests/Academico/SesionesPermisosTests.cs` – matriz 401/403, validaciones 400 sin tocar la base (proxies `SinBase`) y validación de la configuración al arrancar.
- `backend/tests/AulaCheck.IntegrationTests/E2E/SesionesClaseE2E.cs` – reloj falso, factory, línea base, limpieza y escenario.
- `backend/tests/AulaCheck.IntegrationTests/E2E/SesionesClaseE2ETests.cs` – E2E funcionales.
- `backend/tests/AulaCheck.IntegrationTests/E2E/SesionesClaseConcurrenciaE2ETests.cs` – concurrencia, bloqueo, fallos transaccionales (interceptores) y carreras fuera del bloqueo.

Pruebas antiguas actualizadas (fallaban por cambios legítimos de la Fase 6):

| Prueba | Motivo | Cambio |
|---|---|---|
| `DomainEnumsTests.EstadoSesion_TieneExactamenteLosValoresEsperados` | `Cancelada = 5` | Se agrega el valor. |
| `SesionClaseTests.Constructor_FinUnTickDespues_SeAcepta` | Duración de 15 a 480 min | Reemplazada por `Constructor_LimitesDeDuracion` (14:59 y 480:01 se rechazan; 15:00, 15:01, 7:59:59 y 480:00 se aceptan) y `…_AUnTick`. |
| `RestriccionesCheckTests.Sesion_EstadoInvalido_SeRechaza` | `Cancelada` ya es válido | Usa `Suspendida`, `cancelada`, `Cancelada␠` y `Anulada`; nueva teoría con los 5 estados canónicos aceptados. |
| `RestriccionesCheckTests.Regresion_D02_Hay…CheckDeEnums…` | `CK_AuditoriaSesiones_Accion` | 9 → 10 CHECK binarios. |
| `EstructuraTests.ExistenLas14Tablas…` / `LasMigraciones…` | Tabla y migración nuevas | 15 tablas; 4 migraciones (`_Fase6SesionesYAuditoria`); + 2 FK NO ACTION de la auditoría. |
| `AislamientoTests.LosConteosInicialesSonLosDeLosDatosDemo` | Tabla nueva | 15 conteos; `AuditoriaSesiones` = 0. |
| `GestionRespuestasTests.PostAsignatura_201_LocationYDtoExacto` | `AsignaturaDto` ampliado (aditivo) | + `toleranciaMinutosPredeterminada` (10) y `porcentajeMinimoPredeterminado` (75). |

Infraestructura compartida ajustada: `BaseDePruebas.Tablas` y `AulaCheckDbE2EFixture.Tablas` (+ `academico.AuditoriaSesiones`); `BorrarAcademicosQaAsync` borra antes la auditoría y las sesiones de las asignaturas [QA]; el borrado de usuarios temporales borra antes su auditoría (FK NO ACTION).

## Cobertura de las pruebas obligatorias

| # | Requisito | Dónde | Resultado |
|---|---|---|---|
| 1 | Creación y consulta; paginación; filtros `asignaturaId`, `estado`, `desde`/`hasta`, `serieId` | E2E `Crear_201_…`, `Crear_ConDesfase_…`, `Crear_Validaciones400_404_422`, `Listar_PaginacionOrdenYFiltros`; DB `Repo_Listar_FiltrosYAlcances` | 201 + `Location`, DTO exacto, recorte del título, desfase → UTC, borde exacto de `INICIO_EN_PASADO` (`== ahora` → 422; +1 s → 201). Orden `InicioProgramadoUtc, Id` (creadas en orden inverso). `desde ≤ inicio < hasta`, también con desfase; `desde > hasta` → vacía; página 2147483647 → vacía con total. 400 en fechas sin zona, `estado` en minúsculas, `tamano` 0/101, `pagina` 0, `serieId` inválido. OK |
| 2 | Edición (sin cambios → 200 sin auditoría; `null` → predeterminados; `SESION_NO_EDITABLE`); cancelación con y sin cuerpo y sin `Content-Type` | `Editar_…`, `Cancelar_…`, matriz | Sin cambios: misma respuesta, sin auditoría y huella idéntica. Detalle `Modificada` solo con los campos cambiados. `null` en ambos copia los predeterminados VIGENTES (15/80,5). `asignaturaId` en el cuerpo se ignora. Cancelar: con motivo (recortado), sin cuerpo ni `Content-Type`, cuerpo vacío, `{}`, motivo en blanco → `null`, 500 caracteres con `Ñ"<&>` íntegros, 501 → 400, cuerpo no vacío sin `Content-Type` → 415, JSON roto → 400; permitido con la asignatura inactiva; libera el horario. OK |
| 3 | Inicio y finalización; `FUERA_DE_VENTANA` en sus bordes; `DOCENTE_CON_SESION_EN_CURSO`; `ASIGNATURA_INACTIVA` | `Iniciar_VentanaEnSusBordes_…`, `Iniciar_DocenteConSesionEnCurso_…`, `Configuracion_…` | Inicio − 60 min − 1 tick → 422; inicio − 60 min → 200; fin → 200; fin + 1 tick → 422. `InicioRealUtc`/`FinRealUtc` = hora del servidor (el cuerpo del cliente se ignora). Finalizar antes de la hora programada → 200. Reloj que retrocede → `FinRealUtc = max(ahora, InicioRealUtc)`. Con la hora real, una sesión de 2030 → 422. Otra en curso del mismo docente (otra asignatura) → 409 con el Id; otro docente no bloquea. Inactiva: iniciar/crear/recurrencia → 422; editar/cancelar → 200. Anticipación configurable (15 min) en sus bordes. OK |
| 4 | Matriz estado × acción con 409 y `estadoActual`; 409 antes que 422 | `MatrizDeTransiciones_…` (20 casos), `OrdenDeComprobacion_…` | Solo Programada→EnCurso, EnCurso→Finalizada, Programada→Cancelada y editar Programada dan 200; los otros 16 → 409 `TRANSICION_NO_PERMITIDA`/`SESION_NO_EDITABLE` con `estadoActual`, fila y auditoría sin cambios. Cancelada/Finalizada/EnCurso fuera de ventana y con asignatura inactiva → 409; editar EnCurso/Cancelada con inicio pasado → 409 (no 422); cuerpo inválido sobre cancelada → 400; Programada → 422. OK |
| 5 | Permisos por rol (matriz completa, 401, 403) | `SesionesPermisosTests` (sin base), `Permisos_RolesAjenoYMatricula` | Anónimo → 401 en los 13 endpoints (y token alterado); Estudiante → 403 en escrituras, auditoría (por sesión y global) y parámetros; Docente → 403 en auditoría global y `PUT parametros-asistencia`; Administrador → todo. Un proxy demuestra que los 401/403/400 se deciden sin tocar la base. OK |
| 6 | Acceso a lo ajeno → 404 | `Permisos_RolesAjenoYMatricula` | Docente ajeno y Docente sin ficha → 404 en GET, PUT, iniciar, finalizar, cancelar, crear, recurrencia, auditoría y parámetros; listado vacío; nada cambia. Estudiante con matrícula retirada, sin matrícula o sin ficha → 404; retirar la matrícula quita el acceso de inmediato. Sesiones demo: solo lectura (Administrador y docente01 → 200; auditoría vacía). `DELETE /api/sesiones/{id}` → 405. OK |
| 7 | Recurrencia | `GeneradorRecurrenciaTests`, `Recurrencia_LunesYMiercoles…`, `Recurrencia_LimitesEnSusBordes…`, `Configuracion_…` | Lunes y miércoles 19:00 Tegucigalpa → **01:00Z del martes y del jueves**; 183 días → 201 (27); 184 → 400; **100 sesiones → 201**; 101 → 422 `LIMITE_RECURRENCIA`; 0 → 400; formato de fechas/hora/días → 400; 404 antes que 422; `INICIO_EN_PASADO` si la 1.ª ya pasó (todo o nada). Repetida → 409 sin duplicados (con 100: 20 conflictos en el `detail` y "y 80 más"). Solo la última choca → 409 y ninguna creada. `Location`/`serieId` consultables; edición y cancelación individuales no tocan las demás. Con `America/New_York`: hora inexistente y ambigua → 422 `HORA_LOCAL_INVALIDA` con la fecha; la misma hora local cambia de UTC con el horario de verano. OK |
| 8 | Conflictos de horario y 2601 del índice filtrado | `ConflictosHorarioTests`, `Conflictos_EntreAsignaturasDelMismoDocente_Bordes` (7 casos), DB `IndiceFiltrado_*`, `Repo_HorariosDelDocente_*`, `CarreraFueraDelBloqueo_…` | Parcial izq./der., contenida, contiene e idéntica → 409 con Id y horarios; `fin == inicio` e `inicio == fin` → 201; entre asignaturas del mismo docente → 409; otro docente → 201; una cancelada no bloquea; edición se excluye a sí misma. Índice: dos no canceladas → 2601; con cancelada → OK; reactivar una cancelada que choca → 2601; `QUOTED_IDENTIFIER OFF` → 1934. Carrera real fuera del bloqueo (interceptor) en crear y editar → 409 `CONFLICTO_HORARIO` con el mensaje del índice, sin auditoría ni cambios. OK |
| 9 | Parámetros | `Parametros_…`, `Editar_…`, DB CHECK | Predeterminados 10/75 copiados; personalizados (uno solo → `true` y el otro copiado); cambiar los predeterminados no altera las sesiones existentes (filas idénticas) y sí las nuevas (también en recurrencia); `PUT` solo Administrador (Docente 403, Estudiante 403, anónimo 401), bordes 0/60 y 0/100, 400 en fuera de rango, 3 decimales, faltantes o tipo erróneo, 415, 404. OK |
| 10 | Auditoría: una entrada por operación; `Detalle`; consistencia transaccional; `GET /api/auditoria/sesiones` | `Auditoria_…`, `FalloEn…`, `PerdidaDelAcuse…`, unit `Detalle_*` | Usuario, acción, sesión y `FechaUtc` del servidor (reloj fijado) exactos; DTO sin correo; detalle JSON correcto (`Creada` con `serieId`, `Modificada` `{antes,despues}`, `Iniciada`/`Finalizada` con la hora real, `Cancelada` con motivo); sin `@`, cuentas, JWT, `Bearer`, hashes ni contraseñas, ni en la API ni en la base. Fallo en el guardado de la auditoría (después del INSERT o del UPDATE de la sesión) en crear, recurrencia, editar, cancelar, iniciar y finalizar, fallo en el comando INSERT de la auditoría y fallo en el COMMIT → 500 sin detalles internos y **nada a medias**. Filtros globales (`asignaturaId`, `sesionId`, `usuarioId`, `accion`, `desde`/`hasta`), orden descendente (empates por Id), paginación y 400. OK |
| 11 | Concurrencia e idempotencia (base real) | `SesionesClaseConcurrenciaE2ETests` | Ver la tabla siguiente. OK |
| 12 | Integridad referencial y persistencia | DB `Auditoria_FkSesionYUsuario_…`, `Asignatura_*_Check`, `Auditoria_Accion*`, `Auditoria_Detalle…`; E2E `Persistencia_…` | FK de auditoría (sesión y usuario) y borrados NO ACTION → 547; CHECK binario de `Accion`; `Detalle` > 4000 → 2628; `datetime2(7)` sin pérdida; una instancia nueva de la API devuelve exactamente lo guardado (sesión, auditoría y serie). OK |
| 13 | Compatibilidad con CanvasSimulator | `Canvas_SesionesEnDemoIs1_…`, DB `DatosExistentes_…` | docente02 crea sesiones (individual y serie) en DEMO-IS1; docente01 → 404. La sincronización de la Fase 5 con sesiones existentes → `Exitosa` y sesiones y asignatura IS1 idénticas. `DELETE` de una asignatura con sesiones → 409 (también con solo canceladas); sin sesiones → 204. Las asignaturas importadas tienen 10/75. OK |
| 14 | Regresión de las 1509 existentes | Las tres suites | 1509 → 1740, todas en verde (7 actualizadas, ver arriba). OK |

### Concurrencia e idempotencia (evidencia)

| Escenario | Resultado observado |
|---|---|
| 10 × iniciar la misma sesión | 1 × 200, 9 × 409 `TRANSICION_NO_PERMITIDA` (`estadoActual` EnCurso); 1 auditoría `Iniciada`. Igual con 10 × finalizar y 10 × cancelar. |
| 10 creaciones solapadas del mismo docente (2 asignaturas, Administrador y Docente) | 1 × 201, 9 × 409 `CONFLICTO_HORARIO`; 1 sesión y 1 auditoría. 10 idénticas: igual. |
| 2 recurrencias simultáneas que se pisan (3 rondas) | En cada ronda 1 × 201 con sus 6 sesiones y 1 × 409; la perdedora no creó ninguna. |
| iniciar a la vez dos sesiones distintas del mismo docente (4 rondas) | 1 × 200 y 1 × 409 `DOCENTE_CON_SESION_EN_CURSO`; exactamente 1 `EnCurso`. |
| editar contra iniciar (6 rondas) | Se observaron los dos órdenes: "editar 200 / iniciar 200" (auditoría Creada, Modificada, Iniciada) y "editar 409 `SESION_NO_EDITABLE` (EnCurso) / iniciar 200" (título original). Siempre consistente. |
| Bloqueo de docente01 retenido 20 s por otra conexión | crear → 409 `OPERACION_CONCURRENTE` a los **10,0 s**; cancelar → 409 a los **10,1 s**; docente02 no espera; al soltarlo ambas proceden. |
| Cambio de docente durante la espera | crear, editar e iniciar → 409 `OPERACION_CONCURRENTE` sin cambios; **cancelar y finalizar → 200 (defecto D6-1)**. |
| Pérdida del acuse del COMMIT (TimeoutException transitoria tras confirmar) | El reintento de EF responde 409 (`CONFLICTO_HORARIO` en crear y en recurrencia; `TRANSICION_NO_PERMITIDA` en iniciar); nunca duplicados (1 sesión, 1 `Creada`, 1 `Iniciada`). Ver O6-1. |

## Ejecución final (por proyecto, en serie)

| Suite | Memoria libre antes | Duración | Resultado |
|---|---|---|---|
| UnitTests | 1651 MB | 2,4 s | 755/755 |
| DatabaseTests | 1637 MB | 9,6 s | 236/236 |
| IntegrationTests | 1643 MB (mín. 790 MB durante la ejecución; `sqlservr` estable en 276–284 MB) | 2 min 29 s | 749/749 |

No hubo tiempos de espera agotados ni fallos intermitentes. Los únicos tiempos largos son intencionales: las dos esperas de 10 s del bloqueo (`OPERACION_CONCURRENTE`) y ~2 s en las pruebas de cambio de docente. Salidas en `.tools\qa-f6-final-{unit,db,int}.txt`.

Fallos durante la redacción, todos **de las propias pruebas** y ya corregidos: un cuerpo con desfase cuyo fin quedaba antes del inicio (400 correcto) y la carrera editar/iniciar con el reloj igual al inicio, donde la edición recibía, correctamente, 422 `INICIO_EN_PASADO`.

## Defectos

### D6-1 (media; backend-dev): cancelar y finalizar no comprueban el cambio de docente dentro del bloqueo — CORREGIDO (ver "Regresión de las correcciones")
- **Pasos:** sesión Programada (o EnCurso) de una asignatura de docente01. Otra conexión retiene `sp_getapplock` `AulaCheck:Sesiones:Docente:{docente01}`. docente01 envía `POST /api/sesiones/{id}/cancelar` (o `/finalizar`), que espera el bloqueo. Mientras espera, la asignatura pasa a docente02. Se suelta el bloqueo.
- **Esperado (precisión "Cambio de docente durante la espera del bloqueo"):** 409 `OPERACION_CONCURRENTE`, sin cambios. Es lo que hacen crear, editar e iniciar.
- **Obtenido:** 200; la sesión queda Cancelada (o Finalizada), con la auditoría a nombre de docente01, que ya no es el dueño (después recibe 404 al leerla). La respuesta 200 le devuelve además el DTO de una sesión que ya no le pertenece.
- **Causa:** `SesionesClaseService.CancelarEnBloqueoAsync` (línea 771) y `FinalizarEnBloqueoAsync` (línea 746) no comparan el `DocenteId` actual con el `docenteId` del bloqueo, a diferencia de `IniciarEnBloqueoAsync` (líneas 714–717) y `EditarEnBloqueoAsync` (633–636). La autorización (`PuedeEscribirAsync`) se evalúa antes del bloqueo y no se repite.
- **Evidencia:** `SesionesClaseConcurrenciaE2ETests.CambioDeDocenteDuranteLaEspera_EnOperacionesSobreUnaSesion`. La teoría **fija el comportamiento observado** (`cancelar` y `finalizar` = 200, marcados `DEFECTO D6-1`) para que la suite quede en verde; al corregirse, cambiar esos dos casos a 409.
- **Propuesta:** en ambos métodos, releer `ObtenerAccesoAsync` dentro del bloqueo y devolver 409 `OPERACION_CONCURRENTE` si `acceso.DocenteId != docenteId` (como en iniciar).

## Observaciones

- **O6-1 (baja; mensaje) — CERRADA (ver "Regresión de las correcciones"):** con la pérdida del acuse del COMMIT, la respuesta es 409 como pide el contrato, pero el `detail` dice "No se creó ni modificó ninguna sesión", cuando la sesión sí se creó (el conflicto es con ella misma; su Id aparece en el mensaje). Sugerencia: usar el `verifySucceeded` de la estrategia de ejecución, o un texto que no afirme que no se creó nada. Es un caso de red muy poco frecuente.
- **O6-2 (baja; para Flutter/documentación):** un `PUT` que solo quiere cambiar el título y omite `toleranciaMinutos` y `porcentajeMinimo` (o los envía `null`) vuelve a copiar los predeterminados **vigentes** y pone `parametrosPersonalizados = false`. Si los predeterminados cambiaron después de crear la sesión, esa edición cambia sus parámetros. Es lo que dice el contrato, pero el cliente debe reenviar los valores actuales cuando no quiera cambiarlos. Ahora es una precisión explícita ("`PUT` sin parámetros"), cubierta por `Editar_SinCambiosNoAudita_…`.
- **O6-3 (informativa):** una sesión Programada cuyo inicio ya pasó no admite ninguna edición, ni siquiera del título (422 `INICIO_EN_PASADO`); solo se puede cancelar. Conforme al contrato; ahora es una precisión explícita ("Edición de una sesión vencida"), cubierta por `SesionVencida_NoSeEditaNiElTitulo_SoloSeCancela`.
- **O6-4 (informativa):** al iniciar, `ASIGNATURA_INACTIVA` se informa antes que `FUERA_DE_VENTANA` (ambos 422). Ahora es una precisión del contrato ("Orden de los 422 en iniciar"), ya cubierta por `OrdenDeComprobacion_…`.
- **O6-5 (informativa):** la limitación conocida de la reasignación de docente se comprobó: tras reasignar, docente01 puede quedar con dos sesiones solapadas; editar solo el título → 200; cambiar el horario sin salir del solapamiento → 409; la regla "una sola en curso" usa el docente actual (`LimitacionConocida_…`).
- **O6-6 (informativa; entorno):** las E2E consumen valores de identidad (hoy `IDENT_CURRENT`: SesionesClase 3080, AuditoriaSesiones 1338, Asignaturas 4076, Estudiantes 7231, Matriculas 7528, Usuarios 5887, Sincronizaciones 2736). La huella no incluye la identidad. Además, `IDENT_CURRENT('academico.AuditoriaSesiones')` ya no es 1: la primera auditoría real no tendrá Id 1. No se reinició la identidad (requeriría `DBCC CHECKIDENT`, fuera de lo autorizado).

## Integridad final de AulaCheckDB

- `database/verificacion/huella-datos.sql`: **idéntica** a la tomada al empezar (`.tools\qa-f6-huella-inicio.txt` = `.tools\qa-f6-huella-final.txt`) y, en las 14 tablas anteriores, igual a `.tools\huella-datos-antes-fase6.txt` (la única línea nueva es `academico.AuditoriaSesiones 0 NULL`).
- `academico.AuditoriaSesiones`: **0 filas**. `academico.SesionesClase`: solo las 2 demo (1 Finalizada y 2 Programada, asignatura 1, `ParametrosPersonalizados = 0`, `SerieId` NULL).
- 4 asignaturas (1, 2, 3 y 2846 DEMO-IS1), todas con 10/75; 15 estudiantes, 33 matrículas, 30 vínculos CanvasSimulator, 3 bitácoras, 11 usuarios y 0 revocados.
- 0 datos [QA]: sesiones `[QA]`, asignaturas `QA-`/`QAC-`, fichas `QA…` y usuarios `@qa.aulacheck.test`.

Restricciones respetadas: no se modificó código de producción, no se hicieron commits, no se tocaron las sesiones demo ni los datos de CanvasSimulator, y los temporales (salidas, muestreo de memoria y su script) están solo en `C:\Proyectos\AulaCheck\.tools`.

## Regresión de las correcciones (backend-dev)

Cambios verificados: **D6-1** (cancelar y finalizar comprueban el docente dentro del bloqueo), **O6-1** (textos nuevos de los 409) y las precisiones nuevas del contrato (orden de los 422 en iniciar, sesión vencida y `PUT` sin parámetros).

### Pruebas ajustadas o agregadas
- `SesionesClaseConcurrenciaE2ETests.CambioDeDocenteDuranteLaEspera_EnOperacionesSobreUnaSesion`: los 4 casos (editar, iniciar, cancelar y finalizar) esperan ahora **409 `OPERACION_CONCURRENTE`** con el texto exacto, la fila idéntica y ninguna auditoría nueva. Después, docente02 (el nuevo dueño) sí puede cancelar o finalizar, y docente01 recibe 404. **D6-1 cerrado.**
- Nueva `CambioDeDocenteYDeEstadoDuranteLaEspera_OrdenDeComprobacion`: el estado y el docente cambian durante la espera. En iniciar va primero el estado → 409 `TRANSICION_NO_PERMITIDA` con `estadoActual`, que es lo aceptado según la nota de backend-dev. En cancelar y finalizar va primero el docente → 409 `OPERACION_CONCURRENTE`. Ninguno deja cambios ni auditoría.
- `ConflictosHorarioTests.Mensaje_IncluyeIdYHorarios_…` usa el texto nuevo, que termina en "Consulte las sesiones antes de reintentar.", y exige que no aparezca "No se creó".
  - **¿Por qué no falló antes la aserción de la línea 91?** Sí se ejecuta, pero solo cuando pasa la de la línea 86. xUnit detiene la prueba en la primera aserción que falla, y la de la línea 86 ya fallaba con el texto antiguo. Las dos usaban el texto antiguo y las dos están actualizadas.
- Nueva `ConflictosHorarioTests.Mensajes409_TextosDelContrato`: fija el texto de `OPERACION_CONCURRENTE` y el final del 409 del índice.
- E2E:
  - el 409 de conflicto termina en ". Consulte las sesiones antes de reintentar.";
  - el 409 `OPERACION_CONCURRENTE` del bloqueo retenido tiene el texto exacto. **O6-1 cerrada.**
- Nueva `SesionVencida_NoSeEditaNiElTitulo_SoloSeCancela`: con el inicio pasado, `PUT` solo del título → 422 `INICIO_EN_PASADO` e iniciar → 422 `FUERA_DE_VENTANA`, sin cambios; cancelar → 200.
- Las otras dos precisiones ya estaban cubiertas:
  - "`ASIGNATURA_INACTIVA` antes que `FUERA_DE_VENTANA`": `OrdenDeComprobacion_…`.
  - "`PUT` sin parámetros": `Editar_SinCambiosNoAudita_…`.
- No quedan aserciones con los textos antiguos ("No se creó ni modificó…", "Intente de nuevo en unos segundos").

### Ejecución (Release, proyectos por separado)
| Suite | Memoria libre antes | Duración | Resultado |
|---|---|---|---|
| UnitTests | 2284 MB | 2,4 s | **756/756** (+1) |
| DatabaseTests | 2278 MB | 9,3 s | **236/236** |
| IntegrationTests | 2326 MB (mín. 1456 MB; `sqlservr` 258–276 MB) | 1 min 57 s | **753/753** (+4: 3 casos del orden de comprobación y la sesión vencida) |
| **Total** | | | **1745/1745** |

### Ejecuciones previas con el equipo sin memoria (entorno; analizadas y descartadas)
Hubo 2 ejecuciones previas de IntegrationTests que empezaron con 1586 MB y 894 MB libres. La memoria libre bajó hasta 483 y 415 MB, `sqlservr` quedó paginado (143–200 MB de memoria) y SQL Server se estancó. Un `sqlcmd` trivial tardó **169 s** y había 33 peticiones activas.
- **Duración y resultado:** 40,8 y 43,7 min; ambas con 738/753 correctas y 15 fallos cada una.
- **Causa de los fallos:** todos son tiempos de espera de SQL Server:
  - "tiempo de espera caducado durante la fase previa al inicio de sesión";
  - "Se agotó el tiempo de espera de ejecución";
  - `TimeoutException` con el diagnóstico de `DiagnosticoSql` (`[memoria-sql] … fallos de pagina=7054801`).
- **Fallos en cascada:** los 500 de la API correspondían a `SqlException` de tiempo agotado. En la primera ejecución, los 3 fallos de `AulaCheckDbE2ETests` fueron consecuencia de usuarios [QA] cuya limpieza había agotado el tiempo; el fixture los borró al final.
- **Qué pruebas fallaron:** en la 1.ª, E2E de las Fases 4 y 6; en la 2.ª, solo `SincronizacionCanvasE2ETests`, mientras que todas las de la Fase 6, incluida D6-1, pasaron.
- **Conclusión:** es el mismo fenómeno de O5-9 y del "Fallo intermitente" de la Fase 4 (parte B). No se debe a ningún defecto. La huella quedó idéntica después de cada ejecución, sin restos que limpiar.
- **Evidencia:** `.tools\qa-f6r-int.txt`, `.tools\qa-f6r2-int.txt`, `.tools\qa-f6r-mem.csv` y `.tools\qa-f6r2-mem.csv`.
- **Ejecución válida:** la 3.ª, con 2,3 GB libres, terminó 753/753 en 1 min 57 s (`.tools\qa-f6r3-int.txt` y `.tools\qa-f6r3-mem.csv`).

### Integridad tras la regresión
- `huella-datos.sql`: **idéntica** a la inicial (`.tools\qa-f6r3-huella-final.txt`).
- `AuditoriaSesiones` tiene 0 filas, y solo quedan las 2 sesiones demo (Id 1 Finalizada e Id 2 Programada).
- 4 asignaturas, 15 estudiantes, 33 matrículas, 30 vínculos, 3 bitácoras, 11 usuarios y 0 revocados.
- 0 datos [QA].
