# Fase 7 – Resultados de QA: simulador de Zoom, ingesta, emparejamiento y participaciones

Fecha: 2026-11-12/13. Fuente de verdad: `docs/contrato-api.md`, sección "Fase 7", incluidas sus "Precisiones (revisadas después de la implementación)". Oráculo de los escenarios: tabla "Escenarios y resultado esperado" de `simulators/data/zoom/README.md`. Código bajo prueba: el árbol de trabajo sin commit sobre `f188c1d` (tag `fase-6`). **No existe ninguna conexión real con Zoom: todo es SIMULADO (`ZoomSimulator`).**

## Resumen

| Proyecto | Antes (línea base) | Después | Resultado final |
|---|---|---|---|
| AulaCheck.UnitTests | 756 (2 fallos esperados: 6.ª acción de auditoría) | **846** (+90) | 846/846 |
| AulaCheck.DatabaseTests | 236 (4 fallos esperados por la migración y 2 por un estancamiento de SQL Server) | **264** (+28) | 264/264 |
| AulaCheck.IntegrationTests | 753 | **823** (+70) | 823/823 |
| **Total** | 1745 | **1933** (+188) | **1933/1933** |

- Compilación `Release`: 0 advertencias, 0 errores.
- **Defectos:** 1 (D7-1, baja) — **corregido y verificado** en la regresión. **Observaciones:** 4.
- **Integridad final:**
  - `huella-datos.sql` es **idéntica** a la inicial;
  - 0 filas en `AuditoriaSesiones` y en `VinculosParticipante`;
  - 26 eventos, 1 reunión, 12 participaciones y 2 sesiones;
  - 0 datos [QA].

## Entorno y método

- SDK .NET 10 local (`scripts\dotnet.ps1`), `Release`. API solo en memoria (TestServer); no se abrió ningún puerto ni se usó ningún emulador. Única base: AulaCheckDB. Temporales solo en `.tools\` (`qa-f7-*`).
- **Reloj falso** (`RelojFalso`) inyectado en `SesionesClaseService` y en `IngestaZoomService` (iniciar, finalizar, ventana de eventos, margen de tardíos y fechas de proceso). JWT y sellos siguen con la hora real.
- **Datos de prueba:**
  - sesiones `[QA]` en asignaturas `QA-…` (sección `QA`), en una semana aleatoria entre 2030 y 2045;
  - fichas `QA-{sufijo}-{N}` matriculadas (el orden por número de cuenta coincide con el marcador `{matriculado:N}`);
  - reuniones y eventos propios de cada prueba;
  - la compatibilidad con Canvas usa una sesión `[QA]` sobre DEMO-IS1.
- **Limpieza:**
  - Por línea base dinámica (`SesionesE2E`), en una sola transacción con `SET QUOTED_IDENTIFIER ON` y en el orden de las FK: VinculosParticipante → EventosParticipante → ReunionesVirtuales → Participaciones → AuditoriaSesiones → SesionesClase.
  - Después, los datos académicos [QA] y los usuarios temporales.
  - Al final se exige la huella completa, que ahora incluye participaciones, reuniones, eventos y vínculos.
  - El fixture de la colección y `BorrarAcademicosQaAsync` también borran los datos de Zoom de las asignaturas y fichas [QA].
- **Sesión demo 1:** nunca se persiste nada sobre ella. Su reproceso se observa con un interceptor que captura lo que se iba a guardar y aborta antes de enviarlo a la base.

## Archivos

Nuevos:
- `backend/tests/AulaCheck.UnitTests/Zoom/ZoomPurasTests.cs`: clave de idempotencia, regex de identificadores, `ClasificadorVentana` (márgenes en sus bordes), `ConstructorIntervalos` (reconexiones, dispositivos, mismo instante, desorden, aperturas y cierres, determinismo con la entrada barajada) y `ConciliadorParticipaciones`.
- `backend/tests/AulaCheck.UnitTests/Zoom/SimulatedZoomProviderTests.cs`:
  - los 9 escenarios reales: marcadores, tiempos `Real` y `Escalado`, y omitidos;
  - el generador aleatorio: semilla, límites, ≤ 500 eventos y `participantesOmitidos`;
  - errores con código.
- `backend/tests/AulaCheck.UnitTests/Zoom/IngestaZoomServiceTests.cs`: el servicio real con persistencia en memoria y el simulador real.
  - los 9 escenarios contra el README; repetirlos o reprocesarlos conserva los Id;
  - un correo compartido no identifica a nadie;
  - el primer correo no nulo, comparado sin mayúsculas ni espacios;
  - un vínculo que pierde la matrícula deja de identificar;
  - `EVENTO_FUTURO` con la sesión en curso.
- `backend/tests/AulaCheck.DatabaseTests/ZoomFase7Tests.cs`:
  - migración: datos demo, CHECK binarios de `Resultado`/`Anomalia`, default `Aceptado` e índices;
  - unicidad global de la clave y de los vínculos;
  - FK NO ACTION;
  - `ParticipanteVinculado` (21 caracteres).
- `backend/tests/AulaCheck.IntegrationTests/Academico/ZoomPermisosTests.cs` (sin base): la matriz 401/403 de los 11 endpoints, el 413, validaciones 400 y el filtro `LimiteCuerpo`.
- `backend/tests/AulaCheck.IntegrationTests/E2E/ZoomE2E.cs`: utilidades (sesión con reunión, lotes, participaciones en minutos y huella por sesión).
- `backend/tests/AulaCheck.IntegrationTests/E2E/ZoomE2ETests.cs` (24 pruebas) y `ZoomConcurrenciaE2ETests.cs` (9 pruebas): E2E contra la base real.

Ajustados:
- **Pruebas que esperaban el esquema o el dominio anteriores:**
  - `SesionesFase6DominioTests` (6 acciones; la 7 es la inválida);
  - `SesionesFase6Tests.ColumnasNuevas_…` (`Accion` nvarchar(30));
  - `RestriccionesCheckTests` (12 CHECK binarios);
  - `EstructuraTests` (16 tablas, 5 migraciones y las 3 FK de `VinculosParticipante`);
  - `AislamientoTests` (16 conteos).
- **Infraestructura de pruebas:**
  - `BaseDePruebas.Tablas` y `AulaCheckDbE2EFixture.Tablas`: se agrega `integracion.VinculosParticipante`;
  - limpiezas [QA];
  - `SesionesE2EFactory`: el reloj falso también en la ingesta.

## Cobertura de las pruebas obligatorias

| # | Requisito | Dónde | Resultado |
|---|---|---|---|
| 1 | 9 escenarios contra el README (modo `Real`, reloj falso); `Escalado`; aleatorio | E2E `Escenario_Real_ComoElReadme_…` (9), `Escalado_…`, `Aleatorio_…`, `Escenario_ConMenosMatriculados_…`; unit `IngestaZoomServiceTests`, `SimulatedZoomProviderTests` | Los 9 coinciden **exactamente** con el README: recibidos, nuevos, duplicados, aceptados, rechazados, anomalías con participante e instante, no identificados e intervalos por matriculado. `Escalado` (clase real de 30 min): todos los eventos en `[InicioReal, FinEfectivo]`; la salida en 92 se recorta sin `AJUSTADO_AL_FIN`; `-3` pasa a `-1` con `AJUSTADO_AL_INICIO`. Aleatorio: la misma semilla en dos sesiones de igual forma da la misma línea de tiempo relativa, las mismas anomalías y los mismos intervalos; repetida, todo es duplicado. Límites → 400; `participantesOmitidos` (1 y 29) correcto. OK |
| 2 | Idempotencia y reproceso | los 9 escenarios, `Ingesta_Duplicados…`, `…Reproceso…` | Repetir el escenario: todo duplicado y **huella de la sesión idéntica**. Reprocesar dos veces: `0\|0\|0\|N` y los mismos Id. OK |
| 3 | Reconexiones e intervalos | `reconexiones`, `Ingesta_Duplicados…`, unit | Unión de dispositivos (contenidos o que se tocan; separados no se unen); `reconexiones = intervalos − 1`; en el mismo instante, la salida va antes que el ingreso. OK |
| 4 | Duplicados y desorden | `eventos-duplicados`, `eventos-desordenados`, `Ingesta_Duplicados…` | Duplicados en el mismo segundo con distinto milisegundo, dentro del lote y entre lotes. Un lote desordenado da lo mismo que el ordenado (también con la entrada barajada 10 veces). OK |
| 5 | Salida sin entrada | `salida-sin-entrada`, `Ingesta_Duplicados…` | `SALIDA_SIN_ENTRADA`, sin inventar intervalos; también `INGRESO_REPETIDO`. OK |
| 6 | Cierre de intervalos abiertos | `EnCurso_IntervalosAbiertos_…`, `Finalizar_ConElRelojAtrasado_…` | Con la sesión `EnCurso`, las salidas quedan `null` y `minutosConectadoBruto` cuenta hasta "ahora". `finalizar` cierra en FinReal. Una entrada **= FinReal** y una entrada **> FinReal** (reloj atrasado) se eliminan; el reproceso posterior no cambia nada. OK |
| 7 | No identificados | `Identificacion_…`, escenarios | El listado incluye el correo (solo aquí); la línea de tiempo no incluye correos y conserva los rechazados. OK |
| 8 | Vinculación manual | `Identificacion_…`, `Vinculacion_…`, unit | La auditoría `ParticipanteVinculado` lleva un `Detalle` `{reunionId, idParticipanteExterno, estudianteId, eventos}` sin correo ni nombre, visible por sesión y en el filtro global. La reconstrucción no duplica (se une con el otro dispositivo del estudiante). 409 `PARTICIPANTE_YA_IDENTIFICADO` (identificado por correo o ya vinculado). 422 `ESTUDIANTE_NO_MATRICULADO` en 4 casos: otra asignatura, matrícula retirada, estudiante inactivo e inexistente. 404 si el participante no existe. 422 antes que 404 en una sesión Programada o Cancelada. Se admite con la sesión Finalizada fuera del margen. OK |
| 9 | Identificación | `Identificacion_…`, unit | Un correo con mayúsculas y espacios se identifica. No se identifica a un estudiante de otra asignatura, inactivo ni con la matrícula retirada; al reactivarlo y reprocesar, sí. Un correo compartido no identifica a nadie (unit; en la base es imposible, ver O7-2). OK |
| 10 | Reunión y sesión | `Reunion_…`, `Vinculacion_…`, `Ingesta_Validaciones…` | Crear la reunión: Programada 201 y EnCurso 201 (con un id de 64); Finalizada y Cancelada → 422. `REUNION_EXISTENTE` en la misma sesión y con un id usado por otra. Id generado `SIM-ZOOM-S{id}-{8 hex}`, `Location` y DTO. `SESION_NO_ACTIVA` en Programada y Cancelada, sin guardar nada. `REUNION_NO_CORRESPONDE`: ver O7-3. OK |
| 11 | Tardíos y ventana | `Ventana_MargenDeTardios…`, `Ventana_EventoFuturo…`, unit | `FinReal + 15 min` → admitido; +1 s → todo `Rechazado` `EVENTO_TARDIO`, guardado con el estudiante identificado, con las participaciones intactas (ni el reproceso las cambia). `EVENTO_FUTURO` (igual a "ahora" se acepta; +1 s, no). `FUERA_DE_HORARIO` (anticipación −60 min exacta aceptada; −1 s rechazada; ingreso tras FinReal). `AJUSTADO_AL_INICIO` y `AJUSTADO_AL_FIN`. OK |
| 12 | Permisos | `ZoomPermisosTests` (sin base), `Permisos_DocenteAjeno404_…` | Anónimo → 401 y Estudiante → 403 en los 11 endpoints. La ingesta genérica solo es del Administrador (Docente → 403). Un docente ajeno recibe 404 en los 9 endpoints de la sesión, sin cambios. Un token revocado (logout) da 401. OK |
| 13 | Límites y entradas | `Ingesta_Validaciones…`, `LimiteDeEventos…`, `ZoomPermisosTests` | 413 con Content-Length (300 KB); 256 KB exactos pasan el límite. Sin Content-Length: ver O7-1. 501 eventos → 400; 500 → 200. Ids de 64 sí y de 65 no. Correo de 256 caracteres sí; correo inválido no. Fecha sin zona, tipo inválido, nombre vacío o de 151, lote vacío y proveedor de 31 → 400. Proveedor o reunión desconocidos → 404. 5000 por reunión (4999 + 1 nuevo + 1 duplicado = 5000) → el siguiente da 422 `LIMITE_EVENTOS`, sin cambios. 415 sin Content-Type. Orden 401/403 → 413 → 400 → 404 → 422 comprobado. OK |
| 14 | Concurrencia y transacciones (base real) | `ZoomConcurrenciaE2ETests` | 8 ingestas simultáneas del mismo lote → 6 eventos en total, sin participaciones duplicadas. Ingesta contra finalizar (4 rondas) → siempre consistente, sin abiertas ni interbloqueos. Vinculación contra ingesta (4 rondas) → consistente. Bloqueo `AulaCheck:Zoom:Sesion:{id}` retenido → ingesta y finalizar dan 409 `OPERACION_CONCURRENTE` (unos 10 s) y nada cambia. Un fallo forzado en el guardado de la ingesta, de la vinculación y del escenario → 500 sin detalles y **huella de la sesión idéntica**. OK |
| 15 | Compatibilidad | `Compatibilidad_DemoIs1_…`, `Compatibilidad_ReprocesoDeLaSesionDemo1_…`, `Logs_…` | DEMO-IS1: un estudiante importado DEMO-100x sin usuario se identifica por correo (en mayúsculas), y un escenario completo funciona sobre los 5 matriculados importados. La auditoría de la Fase 6 de la sesión queda intacta (Creada, Iniciada, Finalizada) y la línea base de Canvas, idéntica. **Sesión demo 1**: el reproceso solo habría modificado `ProcesadoEnUtc` de 2 eventos (los del invitado) y nada más; las 12 participaciones quedan idénticas, sin persistir. Logs sin correos completos, cuerpos ni JWT. OK |
| 16 | Regresión de las 1745 | las tres suites | Todas en verde (ajustes indicados arriba). OK |

## Ejecución final (Release, proyectos por separado)

| Suite | Memoria libre antes | Duración | Resultado |
|---|---|---|---|
| UnitTests | 1484 MB | 2,8 s | 846/846 |
| DatabaseTests | 1491 MB (recompilada luego con las de la Fase 7) | 29 s | 264/264 |
| IntegrationTests | 1818 MB (mín. 724 MB; `sqlservr` 239–294 MB) | 3 min 10 s | 823/823 |

### Ejecuciones con fallos por el entorno (analizadas)
- **Línea base de DatabaseTests:** además de los 4 fallos esperados, `DiagnosticoTiempoAgotadoTests` falló 2 veces porque SQL Server tardó 1 min 41 s en responder (926 MB libres). En las ejecuciones siguientes, con más memoria, pasó.
- **1.ª ejecución completa de IntegrationTests** (1231 MB libres, mínimo de 556 MB y `sqlservr` paginado hasta 145 MB): duró **31 min 54 s** y tuvo 818/823 correctas.
  - Los 5 fallos duraron entre 2 y 9 min cada uno. Todos son tiempos de espera de SQL Server en el inicio de sesión o en la ejecución, o fallos de limpieza por esa causa.
  - Uno de ellos es de Canvas: no llegó al punto del fallo programado, porque falló antes por tiempo agotado.
  - Las 5 se repitieron solas con 1,7 GB libres: 10/10 en 1 min 23 s.
- **2.ª ejecución completa** (1744 MB libres; la memoria libre bajó a 762 MB durante la ejecución): 822/823 correctas.
  - Falló `Ventana_EventoFuturo_FueraDeHorarioEnSusBordes_YAjustes`: un 500 a los 34 s, lo que concuerda con el tiempo de comando de 30 s durante esa caída de memoria.
  - No se reprodujo en 4 ejecuciones posteriores (3 aisladas y 1 con las 33 E2E de Zoom con logs detallados).
- **3.ª ejecución completa**, la válida: **823/823** (`.tools\qa-f7-final-int3.txt` y `.tools\qa-f7-mem3.csv`).
- Es el mismo fenómeno de O5-9 y de la Fase 6: SQL Server paginado cuando la memoria libre baja de ~1 GB.
- Después de cada ejecución fallida se comprobó que no quedaban restos y que la huella era idéntica.
- La evidencia está en `.tools\qa-f7-base-db.txt`, `qa-f7-final-int.txt`, `qa-f7-mem.csv`, `qa-f7-final-int2.txt`, `qa-f7-mem2.csv`, `qa-f7-rerun.txt`, `qa-f7-ventana-{1,2,3}.txt` y `qa-f7-zoom-detallado.txt`.
- Fallos de las propias pruebas durante la redacción, ya corregidos:
  - el orden de un texto de anomalías (es cronológico);
  - `noIdentificados` en la prueba del límite (los 4999 insertados no tienen correo);
  - la ambigüedad entre dos métodos `EscenarioAsync`;
  - la cabecera Content-Length que HttpClient calcula después de enviar.

## Defectos

### D7-1 (baja; backend-dev): la clave de idempotencia puede colisionar entre reuniones distintas — CORREGIDO (ver "Regresión de la corrección de D7-1")
- **Pasos:** dos sesiones activas con reuniones `R:X` y `R` (el `:` está permitido en los dos identificadores). Se ingiere `ParticipantJoined` de `P` en `R:X` y, en el mismo segundo, de `X:P` en `R`.
- **Esperado:** el segundo es un evento distinto (otra reunión y otro participante): se guarda (200, 1 nuevo).
- **Obtenido:** las dos claves son `ZoomSimulator:R:X:P:Ingreso:{instante}`. Como `UX_EventosParticipante_ClaveIdempotencia` es global, el INSERT falla con 2601 y la API responde **409 `OPERACION_CONCURRENTE`**. Reintentar nunca funciona, así que el evento legítimo se pierde. Con otro instante sí se guarda.
- **Evidencia:** `ZoomE2ETests.Defecto_D7_1_ClaveDeIdempotencia_ColisionEntreReunionesConDosPuntos` (fija el comportamiento observado) y `ZoomFase7Tests.Evento_InsertSinResultado_UsaElDefaultAceptado_YLaClaveEsUnicaGlobalmente`.
- **Causa:**
  - `ClaveIdempotenciaZoom.Crear` (`backend/src/AulaCheck.Application/Zoom/ClaveIdempotenciaZoom.cs`) une los componentes con `:` sin escaparlos;
  - el control de duplicados de `IngestaZoomService.IngerirEnBloqueoAsync` (línea ~557) solo mira las claves de la reunión;
  - `GuardarAsync` (línea ~1113) traduce el 2601 a `OPERACION_CONCURRENTE`.
- **Severidad baja:** requiere identificadores con `:` que se solapen, poco probables con el simulador.
- **Propuesta:** cualquiera de estas opciones.
  - Excluir `:` del patrón de los identificadores (cambio de contrato).
  - O hacer la unicidad por (`ReunionVirtualId`, `ClaveIdempotencia`).
  - O escapar los separadores en la clave, manteniendo el formato de los datos existentes, que no contienen `:` en los identificadores.
  - En cualquier caso, no traducir un 2601 a "concurrente reintentable" cuando no lo es.
- Al corregirlo, cambiar la prueba para que espere 200.

## Observaciones

- **O7-1 (informativa; entorno de pruebas): 413 sin Content-Length.**
  - El filtro `LimiteCuerpo` fija `IHttpMaxRequestBodySizeFeature` (256 KB) y traduce a 413 la excepción del servidor.
  - TestServer no ofrece esa característica: un cuerpo de 300 KB enviado por bloques se lee entero y responde 400. Queda fijado en `ZoomPermisosTests.CuerpoMayorDe256KB_SinContentLength_EnTestServer_…`.
  - La parte propia del filtro se probó con una característica falsa: fija 262144 y devuelve un 413 con ProblemDetails.
  - **No se verificó en Kestrel**, porque habría que abrir un puerto. Conviene comprobarlo una vez con `scripts\run-api.ps1`.
- **O7-2 (informativa): un correo compartido por dos matriculados no puede darse en la base.** `UX_Estudiantes_EmailInstitucional` es única con intercalación CI y los correos se guardan recortados. La regla es defensiva; se probó con el servicio real y persistencia en memoria.
- **O7-3 (informativa): `REUNION_NO_CORRESPONDE` no se alcanza por la API.**
  - El simulador siempre usa la reunión de la sesión.
  - La ingesta genérica busca la reunión por proveedor e identificador, así que una reunión que no coincide da 404.
  - El código existe en `IngerirLoteDelSimuladorAsync`, pero solo un proveedor defectuoso lo produciría.
- **O7-4 (informativa; entorno): las E2E consumen identidades.** `IDENT_CURRENT` tras las pruebas: SesionesClase 5987, EventosParticipante 35293, ReunionesVirtuales 570, Participaciones 1652 y VinculosParticipante 44. La huella no las incluye.

## Integridad final de AulaCheckDB
- `database/verificacion/huella-datos.sql`: **idéntica** a la tomada al empezar (`.tools\qa-f7-huella-inicio.txt` = `.tools\qa-f7-huella-final.txt`). Coincide con `.tools\huella-datos-antes-fase7.txt` más `integracion.VinculosParticipante 0 NULL`.
- 2 sesiones (las demo), 1 reunión, 26 eventos (2 sin `ProcesadoEnUtc`, los del invitado demo, porque no se persistió ningún reproceso), 12 participaciones, 0 auditorías y 0 vínculos de participante.
- 4 asignaturas, 15 estudiantes, 33 matrículas, 30 vínculos CanvasSimulator, 3 bitácoras, 11 usuarios y 0 revocados.
- 0 datos [QA] (sesiones, asignaturas, fichas y usuarios).

Restricciones respetadas:
- no se modificó código de producción y no se hicieron commits;
- no se tocaron los datos demo ni los de CanvasSimulator;
- temporales solo en `C:\Proyectos\AulaCheck\.tools`;
- no se abrieron puertos ni se detuvieron procesos ajenos.

## Regresión de la corrección de D7-1

Corrección verificada:
- `IdReunionExterna` e `IdParticipante` usan ahora `[A-Za-z0-9._-]{1,64}`, sin `:`, en la API, en Application y en el simulador;
- `ClaveIdempotenciaZoom.Crear` rechaza un componente con `:`;
- un 2601 sobre `UX_EventosParticipante_ClaveIdempotencia` responde 409 `CONFLICTO_IDEMPOTENCIA` (no reintentable).

### Pruebas ajustadas o agregadas
- **Unitarias:**
  - `ZoomPurasTests.IdExterno_Regex`: `a.b_c:d-E9` y `:` son inválidos; `a.b_c-E9`, válido.
  - Nueva `Clave_ComponenteConDosPuntos_Lanza`: proveedor, reunión o participante con `:` → `ArgumentException`.
  - `SimulatedZoomProviderTests`: los identificadores de los 9 escenarios cumplen el patrón nuevo.
  - Nueva `Escenario_ConDosPuntosEnElIdentificador_EsFormatoInvalido`: copia temporal en `.tools\qa-canvas-*`, borrada al terminar.
- **E2E:** la prueba `Defecto_D7_1_…`, que fijaba el 409 `OPERACION_CONCURRENTE`, se reemplazó por dos pruebas.
  - `D7_1_Corregido_IdsConDosPuntos400_…`:
    - con `:`, la ingesta (en el participante o en la reunión), la creación de la reunión y la vinculación por ruta → 400, sin cambios;
    - **2601 forzado:** se inserta por SQL, en la reunión [QA] de otra sesión, la clave exacta que la API calculará para la primera. La ingesta responde **409 `CONFLICTO_IDEMPOTENCIA`** con el `detail` del contrato, que no invita a reintentar.
    - Repetida, da el mismo resultado, y el otro evento del lote tampoco se guarda (huella de la sesión idéntica).
  - `D7_1_Corregido_EscenarioConDosPuntos_500ErrorSimulador_…`: con un escenario cuyo participante tiene `:`, la API responde **500 `ERROR_SIMULADOR`**, sin la ruta en la respuesta y sin guardar nada.
- **Prueba intermitente de la Fase 5 corregida:** `SincronizacionCanvasE2ETests.Error547_…` buscaba el texto "547" en toda la respuesta.
  - Falló una vez porque la fracción de segundo de `inicioUtc` era `…20.9315472Z`, que contiene "547": un falso positivo de la prueba, no un defecto.
  - Ahora busca "547" como número aislado y fuera de los instantes.

### Ejecución (Release, proyectos por separado; sin ejecuciones previas en marcha)
| Suite | Memoria libre antes | Resultado |
|---|---|---|
| UnitTests | 1925 MB | **852/852** (+6) |
| DatabaseTests | 1939 MB | **264/264** |
| IntegrationTests | 2242 MB (mín. 1109 MB) | **824/824** (+1); 2 min 37 s |
| **Total** | | **1940/1940** |

La ejecución anterior de IntegrationTests (1970 MB libres) dio 823/824 por la prueba intermitente de "547" descrita arriba (`.tools\qa-f7r-int.txt`). La ejecución válida está en `.tools\qa-f7r2-int.txt` y `.tools\qa-f7r2-mem.csv`. No hubo tiempos de espera por memoria.

### Integridad tras la regresión
- `huella-datos.sql`: **idéntica** a la inicial (`.tools\qa-f7r-huella-final.txt`).
- 2 sesiones, 26 eventos, 1 reunión y 12 participaciones.
- 0 filas en AuditoriaSesiones y en VinculosParticipante.
- 0 datos [QA], y ninguna carpeta temporal `qa-canvas-*` en `.tools`.
