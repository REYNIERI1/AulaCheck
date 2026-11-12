# QA – Fase 4 (parte B): gestión académica (asignaturas, estudiantes y matrículas)

- **Fecha:** 2026-11-11
- **Responsable:** qa-tester
- **Alcance:** `AsignaturasService`, `EstudiantesService`, `MatriculasService`, `Resultado`/`Paginacion`, repositorios EF (`GestionAcademicaRepositories.cs`), `UnidadDeTrabajo`, controladores `Asignaturas`, `Estudiantes`, `Matriculas` y `Docentes`, `ResultadosHttp`, métodos nuevos de dominio de `Asignatura`, `Estudiante` y `Matricula`. Regresión de D-05 (D-1 de la parte A), O-1 y O-3, y de toda la parte A y la Fase 3.
- **Fuente de verdad:** `docs/contrato-api.md`, "Fase 4 (parte B)", sus "Precisiones" y la "Matriz de permisos (Fase 4)".

## Entorno y restricciones respetadas
- SDK .NET 10 local (`scripts\dotnet.ps1`), configuración `Release`. La API se hospedó solo en memoria (TestServer): no se abrió ningún puerto.
- Única base: **AulaCheckDB**. Sin migraciones, sin bases nuevas y sin cambiar el modo de recuperación (sigue en `FULL`).
- **Datos demo intactos.** Toda escritura E2E usó datos temporales:
  - asignaturas `QA-<corto>` de la sección `QA`, asignadas a docente01 o docente02 (no modifica al docente);
  - fichas `QA-<corto>` / `[QA] …` / `…@qa.aulacheck.test`;
  - usuarios temporales `[QA]`. El Administrador que escribe es un usuario temporal. Con los docentes demo solo hubo logins correctos y lecturas.
- **Limpieza** en `finally` y en el fixture, antes y después de la colección, en este orden: matrículas → asignaturas/estudiantes → TokensRevocados → usuarios (`AulaCheckDbE2EFixture.BorrarAcademicosQaAsync` y `BorrarRestosQaAsync`). Una sola transacción, con filtros fijos de QA.
- El fixture E2E compara al terminar:
  - los conteos de las 14 tablas;
  - `Id|Activo|SelloSeguridad` de los usuarios que no son [QA];
  - la huella nueva `LeerHuellaAcademicaNoQaAsync`: filas y checksum de Docentes, de las Asignaturas, Estudiantes y Matrículas que no son [QA], y de los Usuarios que no son [QA] (incluido el sello).
- Solo se escribió en `backend/tests/**` y en este archivo. No se modificó código de producción.

## Infraestructura de prueba nueva
- `backend/tests/Compartido/AcademicoEnMemoria.cs` (enlazado en UnitTests e IntegrationTests):
  - Almacén en memoria más `UnidadAcademicaEnMemoria`, una por petición, que implementa los 4 repositorios, `IConsultasDocentes` e `IUnidadDeTrabajo`.
  - Imita a EF: entrega copias rastreadas y los cambios solo se aplican al guardar.
  - Aplica las mismas restricciones que la base: únicas → `Duplicado`, FK → `ReferenciaInvalida`, fila borrada → `RegistroInexistente`, con la misma insensibilidad a mayúsculas.
  - Registra las llamadas en orden. Permite forzar el resultado de un guardado o inyectar una "petición simultánea" (`AntesDeGuardar`).
- `FakeApiFactory` ahora reemplaza también `IUnidadDeTrabajo`, `IAsignaturasRepository`, `IEstudiantesRepository`, `IMatriculasRepository` e `IConsultasDocentes`. Una prueba (`FakeApiFactory_NingunServicioDePersistenciaEsDeInfrastructure`) verifica que **ningún** servicio de persistencia resuelto sea de Infrastructure: la suite con fakes no toca la base.
- `E2ETraceApiFactory`: la API contra AulaCheckDB con todos los logs (Trace), para analizar las carreras.
- `CapturaDeLogs.EntradaLog` guarda también el nombre del EventId.

## Compilación
`scripts\dotnet.ps1 build backend\AulaCheck.sln -c Release` → **0 advertencias, 0 errores**.

## Totales
`scripts\dotnet.ps1 test backend\AulaCheck.sln -c Release --no-build`

| Proyecto | Antes (parte A) | Ahora: aprobadas | Fallidas | Omitidas | Total | Nuevas |
|---|---|---|---|---|---|---|
| AulaCheck.UnitTests | 259 | 476 | 0 | 0 | 476 | +217 |
| AulaCheck.DatabaseTests | 164 | 182 | 0 | 0 | 182 | +18 |
| AulaCheck.IntegrationTests | 291 | 553 | 0 | 0 | 553 | +262 |
| **Total** | 714 | **1211** | **0** | **0** | **1211** | **+497** |

Estos son los totales finales:
- La primera ronda terminó con 1162 de 1162.
- La ronda de regresión de D-B1, D-B2 y O-B2 terminó con 1207 (ver "Ronda de regresión" más abajo).
- La corrección del fallo intermitente agregó 4 pruebas de base de datos (ver "Fallo intermitente").

- La línea base (código de la parte B con las pruebas de la parte A) dio **714/714 en verde**, sin fallos previos que analizar.
- Las E2E completas se ejecutaron 6 veces; la última, con los 42 casos finales. Las de concurrencia, junto con D-05, se repitieron 5 veces más. Todas terminaron en verde salvo los dos fallos de redacción que se describen a continuación.
- Fallos durante la redacción, ambos **de las propias pruebas** y ya corregidos:
  1. una búsqueda por correo con un texto que no estaba en el correo;
  2. una expectativa de orden ordinal. La base usa `Modern_Spanish_CI_AS`, que ordena `QA-x_C` antes que `QA-x-B`; la prueba ahora compara con el `ORDER BY` de la propia base.

Detalle de las pruebas nuevas:
- **Unit:**
  - `AsignaturasServiceTests` 67, `EstudiantesServiceTests` 48, `MatriculasServiceTests` 41.
  - `GestionAcademicaDominioTests` 34, `ResultadoYListadosTests` 17.
  - `SesionServiceTests` +5 (O-3).
- **Integración con fakes:**
  - `GestionPermisosTests` 84, `GestionValidacionTests` 78, `GestionRespuestasTests` 38.
  - `ValidacionSesionTests` +10 (O-1: 1 prueba reemplazada por 11).
- **E2E:** `GestionAcademicaE2ETests` 12.
- **Base de datos:** `GestionAcademicaRepositoriosTests` 14.

## 1. Unitarias (servicios y dominio)
- **Resultados cubiertos:** Ok, Creado, NoEncontrado, Conflicto, NoProcesable y Validacion, en los tres servicios. Se comprueba el mensaje exacto en español y la clave de error (`Codigo`, `NumeroCuenta`, `EmailInstitucional`, `DocenteId`, `Estado`…), sin el sufijo "(Parameter …)".
- **Orden del contrato:**
  - POST de asignatura: Validacion → 422 (docente inexistente) → 409. Con docente inexistente y duplicado a la vez gana el 422, y no se consulta el duplicado.
  - POST de matrícula:
    - 404 de la asignatura antes que 404 del estudiante;
    - 404 del estudiante antes que 422 por asignatura inactiva;
    - con ambos inactivos se informa la asignatura;
    - una matrícula Activa en una asignatura inactiva da 422 antes que 409.
  - PATCH de matrícula:
    - retirar siempre se permite (con la asignatura o el estudiante inactivos);
    - reactivar exige que ambos estén activos (422);
    - repetir el estado actual da 200 sin cambios, aun con todo inactivo.
- **Reactivación:** el POST sobre una matrícula Retirada da `Ok` (no `Creado`), conserva `FechaMatriculaUtc` y no crea una fila nueva.
- **Docente:**
  - una asignatura ajena da NoEncontrado, con el mismo mensaje que una inexistente;
  - el docente sin perfil y el rol Estudiante reciben una página vacía, sin consultar el repositorio;
  - las matrículas de una asignatura ajena dan NoEncontrado y no se listan.
- **Desactivar un estudiante con usuario vinculado:** desactiva o reactiva **ambos** en **un único** `GuardarCambios` y no rota el sello. Si falla el guardado, ninguno cambia.
- **Búsqueda:** el servicio solo recorta. `%`, `_`, `[` y `\` llegan sin transformar al repositorio, y un texto vacío o de solo espacios no filtra.
  - `Listados.PatronContiene` (por reflexión) escapa `\`, `%`, `_` y `[` con `\`. Se probaron 7 casos.
- **Carreras simuladas:** duplicado al guardar → Conflicto (en estudiantes, con el motivo concreto o un mensaje genérico). FK al guardar → NoProcesable o NoEncontrado según la causa. Fila borrada a la vez → NoEncontrado. Dependencia creada a la vez → Conflicto.
- **DELETE:** el `detail` enumera las dependencias en el orden del código y termina en "Desactívela/Desactívelo en su lugar.". Una matrícula Retirada también bloquea el borrado.
- **Logs:** EventIds 2001–2004, 2101–2104 y 2201–2203, solo con Ids. Nunca incluyen el número de cuenta, el nombre ni el correo.
- **Dominio:**
  - `Actualizar` y `ActualizarDatos` validan todo antes de asignar, así que la entidad nunca queda a medias. Se probaron los límites exactos (20/150/10/20 y correo de 256).
  - `CambiarEstado` es idempotente, y `AdmiteMatriculas` se probó en ambos estados.
  - `Estudiante.CambiarEstado` arrastra al usuario, y lanza una excepción si hay `UsuarioId` sin la navegación cargada.
  - `Activar` y `Desactivar` no arrastran al usuario.
  - `Matricula.CambiarEstado` con un valor no definido lanza `ArgumentException` (`ParamName = estado`) y no cambia el estado.

## 2. Integración con fakes
### Matriz de permisos verificada (84 casos = 21 endpoints × 4 actores)
| Endpoint | Anónimo | Estudiante | Docente | Administrador |
|---|---|---|---|---|
| `POST /api/auth/logout`, `logout-all` | 401 | 204 | 204 | 204 |
| `GET /api/docentes` | 401 | 403 | 403 | 200 |
| `GET /api/asignaturas`, `GET /api/asignaturas/{id}` | 401 | 403 | 200 (suya) | 200 |
| `GET /api/asignaturas/{id}/matriculas` | 401 | 403 | 200 (suya) | 200 |
| `POST /api/asignaturas` | 401 | 403 | 403 | 201 |
| `PUT /api/asignaturas/{id}` | 401 | 403 | 403 | 200 |
| `PATCH /api/asignaturas/{id}/estado` | 401 | 403 | 403 | 200 |
| `DELETE /api/asignaturas/{id}` | 401 | 403 | 403 | 204 |
| `POST /api/asignaturas/{id}/matriculas` | 401 | 403 | 403 | 201 |
| `PATCH /api/asignaturas/{id}/matriculas/{estudianteId}` | 401 | 403 | 403 | 200 |
| `GET /api/estudiantes`, `GET /api/estudiantes/{id}` | 401 | 403 | 403 | 200 |
| `POST /api/estudiantes` | 401 | 403 | 403 | 201 |
| `PUT /api/estudiantes/{id}` | 401 | 403 | 403 | 200 |
| `PATCH /api/estudiantes/{id}/estado` | 401 | 403 | 403 | 200 |
| `DELETE /api/estudiantes/{id}` | 401 | 403 | 403 | 204 |
| `GET /api/docentes/me/asignaturas` (Fase 3) | 401 | 403 | 200 | 403 |
| `GET /api/estudiantes/me/matriculas` (Fase 3) | 401 | 200 | 403 | 403 |

- Todas las filas coinciden con el contrato.
- En cada caso se comprueba:
  - el ProblemDetails de 401 (con `WWW-Authenticate: Bearer`) y de 403;
  - que un 401 o 403 **no escribió nada**: sin guardados, sin revocaciones y sin rotaciones;
  - que la respuesta no contiene hash, sello ni `sst`.
- Un rol con otra grafía ("administrador", "ADMINISTRADOR", "Admin") recibe 403 al escribir.
- El Docente sin ficha recibe una lista vacía y 404 en el detalle y en las matrículas.

### 400 de validación (78 casos)
- **Longitudes**, medidas ANTES del recorte (por ejemplo, un código de 19 caracteres con 4 espacios da 400):
  - asignatura: 21/151/11/21;
  - estudiante: 21/151/258;
  - límites exactos → 201.
- **Campos:** campos nulos o vacíos; `docenteId` 0, −1, nulo o `"abc"`; JSON mal formado; correo con un formato no válido.
- **PATCH de estado:**
  - `{}`, `{"activa":null}`, `{"activa":"si"}`, `{"activo":null}` o la propiedad equivocada → 400;
  - cuerpo vacío con `Content-Type: application/json` → 400;
  - **sin cuerpo y sin Content-Type → 415** (ver O-B3).
- **`estado`:** `activa`, `ACTIVA`, `retirada`, `Inactiva`, `""`, `" Activa"`, `"Activa "`, `"1"`, `"Activa\n"`, `null` o un número → 400.
  - En la consulta, `?estado=activa`, `RETIRADA`, `Otro` o `1` → 400; `Activa` y `Retirada` → 200 y filtran.
- **POST de matrícula:** `{}`, `estudianteId` 0, −4 o nulo → 400.
- **Paginación:**
  - `tamano` 0, 101 o −1, y `pagina` 0, −1 o `abc` → 400;
  - `activa=quiza`, `activo=2` y un `periodo` de 21 → 400;
  - `buscar` de 101 → 400 y de 100 → 200;
  - `tamano` 1 y 100, y `pagina=2147483647` → 200 (sin desbordamiento).
- Los mensajes de las DataAnnotations están en español (ver O-B2 para los errores de formato).

### Respuestas (38 casos)
- **201 + Location:**
  - asignatura → `/api/asignaturas/{id}`, y el GET de esa Location devuelve el mismo cuerpo;
  - estudiante → `/api/estudiantes/{id}`;
  - matrícula → `Location: /api/asignaturas/{id}/matriculas` exacto.
  - Una reactivación da 200 sin Location.
- **DTO exactos:** AsignaturaDto (+ docente), EstudianteDto (`usuarioId: null`), MatriculaDto (fecha con `Z`), página `{items,total,pagina,tamano}` y DocenteResponse.
- **ProblemDetails** de 404, 409 y 422 en 24 escenarios, con `detail` en español exacto, `title` estándar ("Not Found", "Conflict", "Unprocessable Entity") y `traceId`, sin escrituras. Además, 422 por asignatura o estudiante inactivos, y reactivar por PATCH en una asignatura inactiva → 422.
- **Rutas `me` frente a `{id:int}`:**
  - `/api/estudiantes/me/matriculas` da 200 al Estudiante y 403 al Administrador (no 400/404);
  - `/api/docentes/me/asignaturas`, 200 al Docente y 403 al Administrador;
  - `/api/estudiantes/me`, `/api/asignaturas/abc` y `/api/estudiantes/abc` → 404.
- **Docente:** la asignatura ajena da 404 con un cuerpo idéntico al de una inexistente (salvo el `traceId`), y sus matrículas también 404.
- **Desactivar (fakes):** el token del usuario vinculado da 401 inmediatamente y vuelve a 200 al reactivar. Un DELETE con usuario vinculado → 409 "…un usuario vinculado…".
- **Sin datos sensibles:** ninguna respuesta ni el OpenAPI contienen `passwordHash`, `selloSeguridad`, `sst`, el hash real ni los sellos de los usuarios falsos. El OpenAPI incluye las 9 rutas nuevas.

## 3. E2E contra AulaCheckDB (12 pruebas, datos temporales)
- **Flujo completo:**
  - crear asignatura (201, Location, fila en la base) y estudiante (201, correo en minúsculas);
  - matricular → 201 con Location al listado; `estudiantesMatriculados` = 1;
  - retirar (PATCH) → 200; el contador queda en 0 y `?estado` filtra; repetir el retiro → 200;
  - reactivar (POST) → 200 sin Location, con la misma fecha y 1 sola fila;
  - matricular de nuevo estando Activa → 409;
  - desactivar la asignatura: POST → 422, retirar → 200, reactivar por POST y por PATCH → 422, y la base sigue en `Retirada`;
  - DELETE de la asignatura → 409 "No se puede eliminar la asignatura porque tiene matrículas. Desactívela en su lugar." y DELETE del estudiante → 409;
  - limpieza.
- **Listados:**
  - Búsqueda **literal** con pares trampa:
    - `5%` frente a `5x`, `a_b` frente a `acb`, `[z]` frente a `z` y `c:\x`: solo aparece el literal;
    - sin distinguir mayúsculas y con recorte;
    - por correo y por número de cuenta;
    - en asignaturas, `100%` frente a `1000` y el código con `_`.
  - Paginación de 7 elementos en páginas de 2: el total real en cada página, el orden de la base y la página 5 vacía con `total = 7`.
  - Filtros `periodo` y `activa`.
- **Duplicados:**
  - Asignatura: POST con el mismo código, sección y periodo (también en minúsculas y con espacios: la intercalación CI lo detecta) → 409.
  - PUT que crea un duplicado → 409, sin cambiar la fila.
  - PUT con sus propios datos o con otro periodo → 200.
  - Docente inexistente → 422.
  - Estudiante: el mismo número de cuenta (también en minúsculas) → 409; el mismo correo (en mayúsculas) → 409; un PUT a la cuenta o al correo de otro → 409. Siempre queda 1 sola fila.
- **Docente (docente01/docente02 demo, solo lectura):**
  - cada uno ve solo las suyas, con `total` = COUNT de la base por `DocenteId` (incluye las inactivas);
  - la ajena → 404 en el detalle y en las matrículas;
  - escribir → 403, y `GET /api/estudiantes` → 403.
- **`GET /api/docentes`:** coincide con la base en Ids, correos y orden (nombre, Id), y no contiene hash ni sello.
- **Desactivar un estudiante con usuario vinculado** (usuario temporal Estudiante vinculado por SQL a una ficha temporal):
  - Desactivarlo:
    - el token da **401 inmediato** en 11 endpoints: los 9 GET protegidos (incluidos los nuevos) más logout y logout-all;
    - el login con ese usuario da 401;
    - en la base, `Estudiantes.Activo = 0` y `Usuarios.Activo = 0`.
  - **Una sola operación:** los logs de EF (Trace) muestran **1** `TransactionStarted` (20200), **un único** `DbCommand` (20101) con `UPDATE [academico].[Estudiantes]` **y** `UPDATE [seguridad].[Usuarios]` en el mismo lote, y **1** `TransactionCommitted` (20202).
  - Reactivarlo: ambos vuelven a 1 y el **mismo** token responde como antes.
  - DELETE → 409 "…un usuario vinculado…".
  - Ningún log contiene el token.
- **DELETE físico sin dependencias:** 204 sin cuerpo; la fila desaparece de la base (COUNT = 0); después, el GET y el DELETE dan 404.
- **Concurrencia** (10 peticiones simultáneas; 5 repeticiones más las corridas completas):
  - 10 POST del mismo estudiante: **1 × 201 y 9 × 409**, ningún 5xx y 1 fila.
  - 10 POST de la misma matrícula: **1 × 201 y 9 × 409** (el resto puede ser 409 o 200), ningún 5xx y 1 fila.
  - Extra: 10 POST de la misma asignatura: 1 × 201 y 9 × 409, y 1 fila.
  - En las 5 repeticiones, **los 9 perdedores llegaron a la restricción única de la base** (9 `SaveChangesFailed`): la carrera real (2601) se tradujo a 409 por `UnidadDeTrabajo`, no por la comprobación previa.

### Análisis de logs de las carreras (evidencia, `E2ETraceApiFactory`, nivel Trace)
Categorías y EventIds de EF Core observados en cada ráfaga (los mismos en las 5 repeticiones):

| Categoría | EventId (nombre) | Nivel | ¿Contiene el valor duplicado? |
|---|---|---|---|
| `Microsoft.EntityFrameworkCore.Update` | 10000 (`SaveChangesFailed`) | **Debug** | **Sí** (9 de 9): el mensaje de la `SqlException` incluye "The duplicate key value is (…)", con el número de cuenta o el correo, `(QA-…, QA, 2026-III)` o `(asignaturaId, estudianteId)`, y la traza de pila |
| `Microsoft.EntityFrameworkCore.Update` | 10004 / 10005 (`SaveChangesStarting` / `Completed`) | Debug | No |
| `Microsoft.EntityFrameworkCore.Database.Command` | 20100 `CommandExecuting`, 20103 `CommandCreating`, 20104 `CommandCreated`, 20106 `CommandInitialized`, 20300 `DataReaderDisposing`, 20301 `DataReaderClosing` | Debug | No (parámetros como `'?'`) |
| `Microsoft.EntityFrameworkCore.Database.Command` | 20101 `CommandExecuted` | Information | No (parámetros como `'?'`) |
| `Microsoft.EntityFrameworkCore.Database.Connection` | 20000–20003, 20005–20008 | Debug | No |
| `Microsoft.EntityFrameworkCore.ChangeTracking` | 10800, 10801, 10803, 10806, 10807, 10808 | Debug | No |
| `Microsoft.EntityFrameworkCore.Infrastructure` | 10403, 10407 | Debug | No |
| `Microsoft.EntityFrameworkCore.Database.Command` | **20102 (`CommandError`)** | — | **No aparece: 0 entradas en todas las corridas** |

- **Entradas de nivel Warning o superior: 0. De nivel Error o superior: 0** (en todas las ráfagas y repeticiones). Se cumple el requisito: **ninguna entrada Error+ contiene el número de cuenta ni el correo**. Las pruebas lo exigen (fallan si aparece alguna).
- **`RelationalEventId.CommandError` NO registra el valor a nivel Error, porque no se emite.**
  - En la evidencia, cada `INSERT` del perdedor registra `CommandExecuted` (20101, Information) y la `SqlException` 2601 aparece después, al consumir el lector del lote. Por eso EF no emite `CommandError`.
  - El único registro con el valor es `SaveChangesFailed`, que la configuración ya baja a **Debug**.
  - No se observó en ninguna de las ~10 ráfagas de cada tipo. No se puede descartar del todo que otro camino de error, por ejemplo un fallo al ejecutar el comando y no al leerlo, lo emitiera. Por eso las pruebas quedan como red de seguridad.
- Con la configuración real (`Default: Information`), lo único que se registraría de la carrera son los `CommandExecuted` (20101, sin valores).

## 4. Regresión de la parte A
- **D-05 (D-1 de la parte A), endurecida y en verde:**
  - 16 logouts simultáneos con el mismo token: **0 entradas de nivel Error** y **0 apariciones del jti** en todas las entradas de la ráfaga. Se probó con la configuración normal (`SesionesE2ETests`) y con todos los niveles, Trace incluido (`D05_LogoutsSimultaneos_ConLogsTrace…`). En las 5 repeticiones: 0 Warning+, 0 `CommandError` y 1 sola fila.
  - En la base de datos, revocar 3 veces el mismo jti no lanza excepciones, deja 1 fila y prevalece la primera revocación.
- **O-1, corregida y en verde:**
  - Una petición con token a una ruta inexistente (`/api/no-existe`, `/api/asignaturas/abc`, `/api/estudiantes/abc`, `/api/estudiantes/me`, `/api/asignaturas/1/matriculas/abc/x`, también por POST) → 404 con **0 llamadas** al repositorio de sesiones, y 404 también con la base caída.
  - 405 con token (DELETE `/api/docentes`, PUT `/api/auth/me`, GET `/api/auth/logout`, PATCH `/api/asignaturas`) → 0 llamadas.
  - Control: una ruta existente hace 1 + 1 consultas.
- **O-3, corregida y en verde:**
  - Unitarias: un jti revocado se reconoce con espacios alrededor (al inicio, al final o con tabulación), se consulta recortado, y un logout con espacios seguido de la validación con el mismo token → `TokenRevocado`.
  - Base de datos: el `SesionesRepository` real guarda el jti recortado y lo reconoce con espacios o sin ellos.
- Toda la parte A y la Fase 3 siguen en verde sin cambiar expectativas, salvo la prueba de O-1, que antes documentaba la consulta a la base y ahora exige 0.

## Defectos
No se encontraron defectos funcionales: todas las reglas del contrato de la parte B se cumplen, incluidos el orden de comprobación, los códigos, los mensajes, la concurrencia y la cascada al usuario.

Estado: **D-B1 y D-B2 están corregidos por backend-dev y verificados** (ver "Ronda de regresión"). Debajo se conserva el reporte original.

### D-B1 (baja; privacidad en logs de nivel Trace): los records de petición nuevos exponen datos personales en `ToString()` — CORREGIDO
- **Pasos:** `E2ETraceApiFactory` (Trace) y `POST /api/estudiantes` (o asignaturas). Ver la salida de `Concurrencia_DiezAltasDelMismoEstudiante…`.
- **Esperado:** el mismo criterio que D-03 de la Fase 3, que enmascaró el correo de `LoginRequest.ToString()`. Ningún log debería incluir el correo completo ni el nombre del estudiante.
- **Obtenido:** `Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvoker` EventId 102 (`ActionMethodExecutingWithArguments`), de nivel **Trace**, registra:
  `Executing action method …EstudiantesController.Crear … with arguments (EstudianteRequest { NumeroCuenta = QA-2ADDF533, NombreCompleto = [QA] QA-2ADDF533, EmailInstitucional = qa-2addf533@qa.aulacheck.test }, …)`. Lo mismo ocurre con `AsignaturaRequest`.
- **Código sospechoso:** `backend/src/AulaCheck.Api/Contracts/GestionAcademicaContracts.cs`, `EstudianteRequest` (y `EstudianteResponse`/`MatriculaResponse`): son records con el `ToString()` generado.
- **Impacto:** solo con Trace activado para `Microsoft.AspNetCore.Mvc` (no es la configuración por defecto). Se sugiere un `PrintMembers` que enmascare el correo, como en `LoginRequest`.

### D-B2 (baja; contrato de idioma y detalle interno): los errores 400 de formato y de enlace están en inglés y revelan tipos .NET — CORREGIDO
- **Pasos:** `POST /api/asignaturas` con `"docenteId":"abc"`, con JSON mal formado o con un cuerpo vacío, o `GET /api/asignaturas?pagina=abc`.
- **Esperado:** `detail` y `errors` en español (contrato, "Idioma"), sin detalles internos.
- **Obtenido:**
  - `"$.docenteId":["The JSON value could not be converted to System.Nullable`1[System.Int32]. Path: $.docenteId | LineNumber: 0 | BytePositionInLine: 74."]` y `"request":["The request field is required."]`;
  - `"$":["'n' is an invalid start of a property name…"]`;
  - `"pagina":["The value 'abc' is not valid."]`;
  - `"":["A non-empty request body is required."]`.
  - Además, la clave `request` es el nombre del parámetro, no el de una propiedad.
- **Código sospechoso:** configuración de MVC en `backend/src/AulaCheck.Api/Program.cs`: no hay `ModelBindingMessageProvider` en español, y `JsonOptions` no oculta el detalle del lector.
- **Impacto:** cosmético o de consistencia; no expone datos. El 400 y la clave de la propiedad son correctos.

## Ronda de regresión: D-B1, D-B2 y O-B2 (corregidos por backend-dev)
Línea base con las correcciones y las pruebas de la primera ronda: compilación con 0 advertencias y **1 solo fallo, esperado**: `GestionAcademicaDominioTests.Asignatura_Constructor_NoValidaElDocente`, que documentaba O-B2 y ahora lanza `ArgumentException`. Se invirtió.

- **O-B2:**
  - `Asignatura_Constructor_DocenteNoPositivo_Lanza` (0, −1 e `int.MinValue`) exige `ArgumentException` con `ParamName = docenteId`, y el 1 es válido.
  - En el servicio, `Crear_DocenteNoPositivo_Validacion_ComoActualizar` (0 y −7) da Validacion con la clave `DocenteId` sin consultar el repositorio, igual que `Actualizar`.
- **D-B1:**
  - `Contratos/ContratosEnmascaradosTests` (16 casos) prueba el `ToString()` de `EstudianteRequest`, `EstudianteResponse`, `MatriculaResponse`, `MeEstudianteResponse`, `DocenteResponse`, `DocenteResumenResponse`, `UsuarioResponse`, `LoginUserResponse` y `MeResponse`, más los records que los contienen: `AsignaturaResponse`, con su docente, y `LoginResponse`, con su usuario.
    - No aparecen en claro el número de cuenta, el nombre, el correo ni sus partes.
    - El enmascarado esperado es `QA***`, `Ma***` y `ma***@qa.aulacheck.test`.
    - Se probaron valores cortos (`***`), correos con espacios y mayúsculas (se normalizan), un correo sin `@` y valores nulos sin fallo.
    - La igualdad de los records no cambia.
  - `Academico/LogsGestionTraceTests`, con fakes y logs Trace: crear, ver, listar, editar, matricular, listar matrículas, retirar, desactivar, el 409 de duplicado y `GET /api/docentes`.
    - El evento 102 se registra ya enmascarado (`EmailInstitucional = va***@…`).
    - Ningún log, de ningún nivel, contiene la cuenta, el nombre ni el correo, antes ni después de editar.
  - E2E `DB1_CrearYEditarEstudiante_ConLogsTrace_SinDatosPersonalesEnClaro`, contra AulaCheckDB con datos [QA]: POST, PUT, GET y 5 altas simultáneas.
    - El evento 102 (Trace) aparece 8 veces, con 0 valores en claro.
    - 0 entradas Warning+ y 0 `CommandError`.
    - Los únicos registros con valores son los 4 `SaveChangesFailed` (Debug) de la carrera, por diseño (O-B1). La prueba falla ante cualquier otro.
- **D-B2:** `Academico/MensajesValidacionTests` (22 casos).
  - Casos:
    - un tipo incorrecto (`docenteId:"abc"` en POST y PUT, `estudianteId:"cinco"`, `activa:"si"`);
    - JSON mal formado, truncado o un arreglo;
    - un cuerpo vacío con `Content-Type: application/json` en 4 endpoints;
    - `pagina=abc` y `tamano=xyz` en asignaturas y estudiantes, más `activa=quiza`, `activo=2` y `pagina=99999999999`.
  - Todos dan **400 ValidationProblemDetails** (`application/problem+json`) sin escritura.
  - Los mensajes exactos son "El valor del campo no es válido." (con las claves `$.docenteId`, `$` …) y "El cuerpo de la petición es obligatorio." (clave `""`). Las consultas dan, por ejemplo, "El valor 'abc' no es válido…".
  - Ninguna respuesta contiene `System.`, `JSON value`, `The `, `is not valid`, `required`, `Path:`, `LineNumber`, `BytePosition`, `invalid`, `Nullable` ni `Exception`. La clave `request` ya no aparece.
  - Las DataAnnotations siguen igual, y el login con JSON mal formado también queda limpio.
  - Las 78 pruebas de `GestionValidacionTests` siguen en verde: las claves de `errors` no cambiaron.

### O-B7 (baja, nueva): el texto de `buscar` se registra tal cual en los logs detallados
Lo encontró una sonda temporal, ya borrada, con `LogsTraceApiFactory`. `GET /api/estudiantes?buscar=valentina.ruiz@qa.aulacheck.test` registra:
- `Microsoft.AspNetCore.Hosting.Diagnostics` EventId 1 y 2 (**Information**): `Request starting HTTP/1.1 GET http://localhost/api/estudiantes?buscar=valentina.ruiz%40qa.aulacheck.test`;
- `ControllerActionInvoker` EventId 102 (**Trace**): `…EstudiantesController.Listar … with arguments (…, 1, 20, valentina.ruiz@qa.aulacheck.test, …)`.

No es parte de D-B1: el `buscar` es un `string` escalar y no un record. Con la configuración real (`"Microsoft.AspNetCore": "Warning"`) **no se registra**; solo aparece si se suben los logs de ASP.NET Core a Information o Trace. Se sugiere documentarlo. Si se quiere evitar, se puede filtrar la cadena de consulta en el registro de peticiones. La prueba de D-B1 con fakes busca un texto que no es dato personal, por este motivo.

## Fallo intermitente (DatabaseTests 177/178 en la verificación del coordinador)
### Evidencia del coordinador
La primera corrida de la suite, justo después de una compilación limpia, dio:
- DatabaseTests: **177/178 en 1 m 13 s**;
- IntegrationTests: 553/553 en **1 m 23 s**.

Lo normal es 5–6 s y 15–17 s. Las 5 corridas siguientes quedaron en verde. No hay TRX de esa corrida, así que no se conoce la prueba exacta.

### Revisión del código (candidatas descartadas)
- **Bloqueo entre proyectos** (`BloqueoAulaCheckDb`):
  - las 9 clases de DatabaseTests están en la colección del fixture, que toma el bloqueo antes de leer los conteos; las E2E lo toman en `InitializeAsync` y lo sueltan después de limpiar;
  - las pruebas de IntegrationTests que no son E2E no tocan AulaCheckDB: lo verifica `FakeApiFactory_NingunServicioDePersistenciaEsDeInfrastructure`, y `AulaCheckApiFactory` no migra ni siembra;
  - con TRX se comprobó que las ventanas de DatabaseTests y de las E2E **nunca se solaparon**;
  - la espera máxima del bloqueo (10 min) es explícita y suficiente.
- **Reloj:**
  - ninguna prueba de DatabaseTests compara con `DateTime.UtcNow`;
  - la única comparación con `SYSUTCDATETIME()` usa el reloj del propio servidor, con una tolerancia de −1 s / +30 s.
- **Conteos y otros datos:** las comparaciones de conteos no pueden ver filas [QA] de otro proyecto, por el bloqueo. Ninguna prueba depende de `IDENT_CURRENT`, y los `Max(Id)+N` solo buscan un Id inexistente.
- **Bloqueos entre conexiones de las propias pruebas:** la base usa `READ_COMMITTED_SNAPSHOT ON`, así que las lecturas no se bloquean. Solo `AislamientoTests` abre una segunda conexión, y lo hace sin conflicto.

### Reproducción
- **Corridas normales:** 5 normales, 3 con compilación limpia (`--no-incremental`) seguida de la suite, y 10 con un monitor de bloqueos (DMV de solo lectura, cada 0,7 s). Todas en verde.
- **Contención:** 8 corridas de las E2E y DatabaseTests lanzados a la vez. **La primera falló** (`.tools/qa-trx/cont-e2e1_*.trx`):
  - Hubo un **estancamiento de ~90 s** en AulaCheckDB, de 19:51:20 a 19:52:51:
    - `Logout_EliminaLosVencidos…` tardó 61 s y falló con `SqlException` "Se agotó el tiempo de espera de ejecución" (30 s) en la limpieza;
    - la prueba siguiente, `Reinicio_TokenRevocado…`, tardó 30,1 s.
    - Después, todo volvió a tiempos normales.
  - La limpieza fallida dejó 2 usuarios [QA], y eso hizo fallar **en cascada** a `NoQuedanUsuariosQa`, `Contrasenas_…` y `Admin_Usuarios_…` (13 usuarios en lugar de 11). El fixture los borró al final y la integridad quedó intacta.
  - DatabaseTests esperó el bloqueo y corrió después (TRX): no hubo solapamiento.
- **Registro de errores de SQL Server** (solo lectura), en **el mismo segundo**:
  `2026-11-11 19:51:20 A significant part of SQL Server process memory has been paged out. This may result in a performance degradation. Working set (KB): 235336, committed (KB): 461892, memory utilization: 50%.`
  - Hay entradas anteriores del mismo tipo de problema: a las 17:23 "Long asynchronous API Call … exceeding 1000ms", a las 17:58 "sp_server_diagnostics encountered a long delay" (28 s) e informes de memoria (MSR) a las 16:10 y 16:15.
  - Hay 16 GB de RAM, con ~1,9 GB disponibles: además de las pruebas estaban abiertos el IDE y el emulador del usuario.

### Causa
**Ambiental, no de producción ni de la lógica de las pruebas:**
- Con presión de memoria, sobre todo justo después de una compilación limpia (compilador, nodos de MSBuild y 3 procesos de prueba), Windows pagina a disco la memoria de SQL Server. La instancia responde con retrasos de hasta ~90 s.
- Las pruebas usaban el tiempo de espera por defecto de los comandos (**30 s**), así que la que estaba en curso fallaba por tiempo de espera.
- Encaja con lo que vio el coordinador:
  - DatabaseTests tuvo el bloqueo primero y sufrió el estancamiento: 1 m 13 s y 1 prueba con tiempo de espera agotado;
  - IntegrationTests esperó el bloqueo durante todo ese tiempo y después corrió normal: 1 m 23 s ≈ 73 s + 10 s.
- La prueba concreta del coordinador no se puede identificar sin el TRX. Es la que estuviera ejecutando un comando durante el estancamiento: cualquiera de DatabaseTests que escriba o lea.

**No es un defecto de producción:**
- La API usa 30 s con reintentos (`EnableRetryOnFailure`), lo que es razonable.
- En la corrida reproducida, la API se recuperó: `Reinicio_…` pasó a los 30 s gracias al reintento.

### Corrección (solo en `backend/tests`)
1. **Tiempos explícitos y holgados** (`backend/tests/Compartido/Sql/DiagnosticoSql.cs`, enlazado también en DatabaseTests), aplicados en DatabaseTests (`BaseDePruebas`: EF y `LeerConteos`) y en los helpers del fixture E2E:
   - comandos: **180 s** (antes 30);
   - conexión: `Connect Timeout=60` (antes 15).
   - No cambia nada de lo que se verifica: solo tolera un servidor lento.
2. **Diagnóstico automático** si aun así se agota el tiempo:
   - un `DbCommandInterceptor` (EF) y el helper `EjecutarAsync` (SqlCommand) lanzan un `TimeoutException` que conserva la `SqlException` original y añade un diagnóstico de solo lectura: bloqueos (quién espera a quién, con `program_name`), sesiones con transacciones abiertas y memoria de SQL Server y del sistema;
   - así, un fallo futuro nunca queda sin explicar.
3. **Limpieza sin cascadas:**
   - `AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(params ids)` intenta todos los usuarios aunque alguno falle, después hace la limpieza general y relanza los errores juntos;
   - todos los `finally` de las E2E la usan. `LimpiarAsync` intenta los usuarios aunque falle la limpieza académica;
   - un fallo ya no deja restos que hagan fallar a las pruebas siguientes.
4. **Pruebas nuevas** (`DatabaseTests/DiagnosticoTiempoAgotadoTests`, 4 casos, solo lectura):
   - el contexto usa 180 s y la cadena 60 s;
   - un `WAITFOR` con tiempo de espera de 1 s produce `TimeoutException` con el diagnóstico y la `SqlException` −2 interna;
   - `Capturar` devuelve la memoria de SQL Server y no lanza con una cadena inválida.

### Validación
- **Bloqueo controlado de 40 s:**
  - una sesión `sqlcmd` con `BEGIN TRAN; SELECT … FROM academico.Asignaturas WITH (TABLOCKX, HOLDLOCK); WAITFOR 40 s; ROLLBACK`: solo lectura, sin cambiar datos;
  - mientras tanto, DatabaseTests pasó **182/182**. `RestriccionesCheckTests.Sesion_FinProgramadoNoPosteriorAlInicio_SeRechaza` esperó **33,0 s**: con el tiempo anterior de 30 s habría fallado, igual que en la corrida del coordinador.
- **Compilación limpia** (`--no-incremental`, 0 advertencias) seguida de **6 corridas completas consecutivas** con TRX (`.tools/qa-trx/final1..6_*.trx`): **1211/1211 en las 6**, con DatabaseTests en 6–9 s e IntegrationTests en 15–19 s. El monitor de bloqueos no registró ninguna espera de más de 1 s.
- Después de la validación, el registro de SQL Server no tiene entradas nuevas de paginación.
- **Recomendación para el coordinador:** para verificar fases, ejecutar la suite con más memoria libre (cerrando lo que no se use, sin tocar el emulador del usuario), o simplemente repetir la corrida si el registro de SQL Server muestra "paged out". Con la corrección, un estancamiento de hasta 3 min ya no hace fallar las pruebas, y uno mayor queda diagnosticado en el propio mensaje de error.

## Integridad final de AulaCheckDB
Medida con `database\verificacion\huella-datos.sql` (`sqlcmd -C`, solo lectura) antes de la primera ejecución y después de la última. Entre ambas hubo 6 corridas de las E2E, 5 repeticiones de concurrencia y la suite completa 3 veces en la primera ronda, más 3 corridas completas en la ronda de regresión y unas 30 corridas (completas y de contención) durante el análisis del fallo intermitente. Se volvió a medir al terminar: todo idéntico, con 0 filas [QA] y 0 TokensRevocados.

| Verificación | Inicial | Final |
|---|---|---|
| Huella de las 14 tablas (filas + checksum) | ver abajo | **idéntica** (`diff` vacío) |
| Asignaturas, Estudiantes, Docentes, Usuarios (Id, Email, Rol, Activo, **SelloSeguridad**) | capturados | **idénticos** (`diff` vacío) |
| `seguridad.TokensRevocados` | 0 | **0** |
| Filas [QA]: usuarios / estudiantes / asignaturas / matrículas que no son demo | 0 / 0 / 0 / 0 | **0 / 0 / 0 / 0** |
| Usuarios con intentos fallidos o bloqueo | 0 | 0 |
| Modo de recuperación / migraciones | FULL / 3 | FULL / 3 |

Huella (inicial = final): Asignaturas 3 / -1922688881 · Docentes 2 / 13104 · Estudiantes 10 / 1924037046 · Matriculas 22 / 1515776 · Participaciones 12 / 1518720413 · SesionesClase 2 / -122346049 · EventosParticipante 26 / -1630729439 · ReunionesVirtuales 1 / -1242284715 · VinculosExternos 13 / 1882919489 · Usuarios 10 / -1058434660 · AjustesAsistencia, Asistencias y Sincronizaciones 0 · TokensRevocados 0.

Únicos cambios esperados, que la huella no cubre:
- el `UltimoAccesoUtc` de docente01 y docente02 (logins correctos);
- los contadores de identidad de Asignaturas, Estudiantes y Matrículas, que avanzaron por las filas temporales (`IDENT_CURRENT` = 255 / 459 / 195). No se reinician (`DBCC CHECKIDENT` sería una modificación de la base).

## Observaciones
- **O-B1 (diseño, aceptable):** `SaveChangesFailed` (Debug) incluye el valor duplicado y la traza de pila. Si alguien activa Debug para `Microsoft.EntityFrameworkCore`, el número de cuenta o el correo aparecerán en los logs. No ocurre en Information ni en niveles superiores.
- **O-B2 (consistencia del dominio) — CORREGIDA y verificada (ver "Ronda de regresión"):** el constructor de `Asignatura` no valida `docenteId` (con 0 el servicio responde 422 "El docente indicado no existe."), pero `Actualizar` sí lo valida (400 con la clave `DocenteId`). En la API no se nota, porque `[Range(1, …)]` responde 400 antes.
- **O-B3 (contrato):** un PATCH de estado **sin cuerpo y sin `Content-Type`** responde **415** (ProblemDetails "Unsupported Media Type"), no 400. Con `Content-Type: application/json` y un cuerpo vacío sí responde 400. El 415 no figura en la lista de errores del contrato; se sugiere documentarlo.
- **O-B4 (orden):** los listados se ordenan con la intercalación de la base (`Modern_Spanish_CI_AS`): por ejemplo, `QA-x_C` va antes que `QA-x-B`. Los clientes no deben suponer un orden ordinal.
- **O-B5 (alcance de "misma operación"):** la atomicidad de la desactivación en cascada se demostró con los logs de EF (una transacción y un único lote con los dos UPDATE) y con el estado final de la base. No se provocó un fallo entre los dos UPDATE en la base real. Ese caso está cubierto en las unitarias: si el guardado falla, ninguno de los dos cambia.
- **O-B6 (pruebas con fakes):** la prueba `FakeApiFactory_NingunServicioDePersistenciaEsDeInfrastructure` falla si una fase futura agrega un repositorio y no lo reemplaza en `FakeApiFactory`. Así se evita que la suite "con datos falsos" vuelva a tocar AulaCheckDB, como pasó en la parte A (F-A).
