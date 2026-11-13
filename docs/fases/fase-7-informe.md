# Fase 7 – Simulador Zoom, ingesta de eventos y participaciones (informe técnico)

**Fecha:** 12-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) (Fase 7 y sus precisiones) · **Modelo:** [docs/modelo-datos.md](../modelo-datos.md) · **QA:** [fase-7-resultados](../qa/fase-7-resultados.md) · **Simulador:** [zoom-simulador.md](../integracion/zoom-simulador.md) · **Pendientes:** [pendientes.md](../pendientes.md)

**Alcance según `docs/plan-desarrollo.md`:** "Simulador Zoom e ingesta", verificado con "Escenarios guardados, idempotencia, emparejamiento". Incluye además las mejoras que autorizó el usuario: vinculación manual, reproceso idempotente, generador con semilla, línea de tiempo y límites.

> **Zoom es SIMULADO** (`ZoomSimulator`, datos ficticios). No hay ninguna conexión real. La asistencia (Presente, Tarde o Ausente) **no** se calcula: es la Fase 8. Esta fase deja los intervalos de conexión en `academico.Participaciones`.

## Funcionalidades
1. **Puerto `IMeetingEventSource`** y su adaptador **`SimulatedZoomProvider`**. El motor de ingesta solo conoce los eventos normalizados `ParticipantJoined` y `ParticipantLeft`.
2. **9 escenarios** en `simulators/data/zoom/escenarios/`: asistencia normal, llegada tarde, reconexiones, salida temprana, no identificados, eventos duplicados, eventos desordenados, salida sin entrada y conectado al finalizar.
   - Tiempos relativos al inicio real, en modo `Real` o `Escalado` (este último adapta el escenario a la duración real, para demostraciones).
   - Marcadores `{matriculado:N}`: los JSON no contienen datos personales.
3. **Generador aleatorio reproducible:** con semilla, hasta 60 participantes, 50 % de no identificados, 5 reconexiones y 500 eventos.
4. **Ingesta transaccional e idempotente:**
   - guarda todos los eventos originales, aceptados y rechazados;
   - usa una clave de idempotencia única, compatible con los datos existentes;
   - detecta duplicados dentro del lote y entre lotes;
   - procesa en orden cronológico;
   - detecta las anomalías `INGRESO_REPETIDO`, `SALIDA_SIN_ENTRADA`, `AJUSTADO_AL_INICIO` y `AJUSTADO_AL_FIN`;
   - rechaza de forma auditable `EVENTO_TARDIO`, `EVENTO_FUTURO` y `FUERA_DE_HORARIO`.
5. **Intervalos de conexión:**
   - la construcción es pura y determinista;
   - se unen los intervalos de varios dispositivos del mismo estudiante;
   - se cuentan las reconexiones;
   - la conciliación solo toca las filas que cambian.
   - Al **finalizar** la sesión, las conexiones abiertas se cierran en `FinReal`.
6. **Emparejamiento por correo institucional:** sin distinguir mayúsculas, y solo con estudiantes activos con matrícula activa en la asignatura. Los demás quedan **no identificados** y se pueden consultar.
7. **Vinculación manual** (Administrador o docente dueño):
   - con validación de matrícula activa;
   - auditada como `ParticipanteVinculado`;
   - reconstruye los intervalos sin duplicados.
8. **Eventos tardíos:** se aceptan hasta 15 min después de `FinReal`, si corresponden al horario real. Fuera de ese margen se guardan como `Rechazado` y no modifican las participaciones.
   - **Eventos con la asistencia ya procesada:** se rechazarán (`ASISTENCIA_PROCESADA`) y necesitarán un reproceso explícito en la Fase 8 (P-11).
9. **Línea de tiempo** de la sesión, sin correos.

## Endpoints y permisos
| Endpoint | Administrador | Docente | Estudiante |
|---|---|---|---|
| `POST`/`GET /api/sesiones/{id}/reunion` | ✅ | las suyas | 403 |
| `GET /api/simulador/zoom/escenarios` | ✅ | ✅ | 403 |
| `POST /api/sesiones/{id}/simulador/zoom/escenarios/{nombre}` y `.../aleatorio` | ✅ | las suyas | 403 |
| `POST /api/integraciones/zoom/eventos` (ingesta genérica) | ✅ | 403 | 403 |
| `POST /api/sesiones/{id}/participaciones/reprocesar` | ✅ | las suyas | 403 |
| `GET /api/sesiones/{id}/participaciones` | ✅ | las suyas | 403 |
| `GET /api/sesiones/{id}/participantes-no-identificados` | ✅ | las suyas | 403 |
| `POST .../participantes-no-identificados/{id}/vincular` | ✅ | las suyas | 403 |
| `GET /api/sesiones/{id}/linea-tiempo` | ✅ | las suyas | 403 |

- Anónimo → 401. Una sesión ajena → 404. Se mantienen el JWT, la validación de usuarios activos, la revocación y el RBAC.
- **Límites:**
  - cuerpo ≤ 256 KB (413, también sin `Content-Length`);
  - ≤ 500 eventos por lote y ≤ 5000 por reunión;
  - identificadores `[A-Za-z0-9._-]{1,64}`;
  - fechas con zona.
- **Logs:** los correos se enmascaran. Swagger está documentado.

## Concurrencia y consistencia
- **Bloqueo por sesión:** `sp_getapplock` `AulaCheck:Zoom:Sesion:{id}`, con espera de 10 s, para la ingesta, la vinculación, el reproceso, la creación de la reunión y la finalización.
  - **Orden:** docente → sesión. Solo `finalizar` toma ambos, así que no hay ciclos.
  - Si se agota la espera → 409 `OPERACION_CONCURRENTE`.
- **Transacción única:** eventos, identidades, anomalías, participaciones, vínculo y auditoría se guardan en un solo `SaveChanges` dentro de la estrategia de reintentos.
- **Compatibilidad con los datos demo:** con los 26 eventos de la sesión 1, la construcción reproduce **exactamente** las 12 participaciones existentes y la conciliación da 0 cambios.

## Modelo de datos y migración
Migración **`20261113004512_Fase7IngestaZoom`**: aditiva y aplicada solo en AulaCheckDB. El destino se verificó con `db-update.ps1 -WhatIf` (`.` / `AulaCheckDB` / Windows).

| Cambio | Justificación |
|---|---|
| `EventosParticipante` + `Resultado` (default `Aceptado`, CHECK) y `Anomalia` (NULL, CHECK de 8 códigos); índice (`ReunionVirtualId`, `IdParticipanteExterno`) | Trazabilidad de rechazos y anomalías |
| Tabla `integracion.VinculosParticipante`, con UNIQUE (reunión, participante) y FK NO ACTION | Vinculación manual |
| `AuditoriaSesiones.Accion` de nvarchar(20) a nvarchar(30) (solo amplía), y CHECK + `ParticipanteVinculado` | Auditar la vinculación |

- Sin UPDATE, DELETE ni TRUNCATE. Los 26 eventos demo quedaron `Aceptado` y sin anomalías.
- El `Down` tiene una guarda que impide revertir si ya hay datos de la Fase 7.
- Script de revisión: `database/migraciones/0005_Fase7IngestaZoom.sql`.
- Configuración nueva:
  - `Zoom:MargenEventosTardiosMinutos` (15);
  - `Integrations:Zoom:RutaDatos`.

## Defectos y observaciones
| Id | Descripción | Estado |
|---|---|---|
| D7-1 (baja) | La clave de idempotencia podía coincidir entre reuniones porque `:` (el separador) se admitía en los identificadores. El evento se perdía con un 409 reintentable | **Corregido:** los identificadores no admiten `:`; un 2601 residual responde 409 `CONFLICTO_IDEMPOTENCIA`, que no invita a reintentar. Hay regresión |
| Prueba de la Fase 5 | Falso positivo intermitente: buscaba "547" en toda la respuesta y lo encontraba en una fracción de segundo | Prueba corregida (no era un defecto de producción) |
| O7-1 | El 413 sin `Content-Length` no se podía probar en TestServer | **Verificado en vivo con Kestrel:** 413 |
| O7-2, O7-3 | Correo compartido (imposible por el índice único) y `REUNION_NO_CORRESPONDE` (no se puede alcanzar por la API) | Cubiertas en pruebas unitarias |
| Entorno | 2 ejecuciones completas de QA con tiempos de espera de SQL Server cuando la memoria libre bajó a ~550–760 MB | Descartadas con evidencia. Con más de 1 GB libre, todo pasa (P-06) |

## Agentes
| Agente | Trabajo |
|---|---|
| Arquitecto | Alcance, contrato (puerto, 12 reglas, endpoints, precisiones), modelo, registro de pendientes, líneas base, decisiones (modo Escalado, marcadores, ventana, longitud de la clave, D7-1), verificación en vivo, integridad, informe y commit |
| backend-dev | Dominio, puerto, lógica pura (clave, clasificador, constructor y conciliador), servicio de ingesta, vinculación, reproceso, endpoints, 413, cambio en `finalizar`; D7-1 |
| sql-specialist | Mapeo (incluido el conversor de códigos), migración aditiva verificada con su guarda de `Down`, scripts 0005, huella y estructura |
| integration-specialist | `SimulatedZoomProvider`, 9 escenarios con su resultado esperado, generador con semilla, protección de rutas y guía del simulador |
| qa-tester | 195 pruebas nuevas o actualizadas: unitarias, de base de datos, de permisos y E2E de los 9 escenarios contra la base real, idempotencia, ventana, vinculación, límites, concurrencia y fallos forzados; D7-1; regresión |

## Pruebas
- **Suite completa en una sola corrida:** **1940/1940** en 173 s:
  - 852 unitarias;
  - 264 de base de datos;
  - 824 de integración y E2E.
  Compilación Release con 0 advertencias. Al empezar la fase eran 1745.
- **Cobertura de las 16 categorías exigidas.** Detalle en `docs/qa/fase-7-resultados.md`. Destaca:
  - los 9 escenarios coinciden exactamente con el resultado esperado documentado, con persistencia en memoria y contra la base real;
  - ingestas simultáneas del mismo lote sin duplicados;
  - ingesta contra finalización sin interbloqueos;
  - fallos forzados a mitad de camino sin estados intermedios.

## Verificación en vivo del coordinador
API real en el puerto 5250, que estaba libre (comprobado antes del arranque). **39 comprobaciones; 38 OK.** La única falla era una expectativa errónea del script: la sesión demo 1 tiene **8** estudiantes con 12 intervalos (9 participantes, uno de ellos el invitado no identificado). La base lo confirma.
- **Permisos:** 401, 403 del Estudiante, 403 del Docente en la ingesta genérica y 404 en lo ajeno.
- **Datos demo de la sesión 1 por la API:** 12 intervalos, 1 no identificado (SIM-P-9001) y una línea de tiempo de 26 eventos sin correos.
- **Sesión nueva en DEMO-IS1** (importada de CanvasSimulator):
  - reunión simulada → 201; repetida → 409 `REUNION_EXISTENTE`;
  - escenario con la sesión `Programada` → 422; escenario inexistente → 404.
- **Escenario `reconexiones` (Escalado):** 19 recibidos, de los que 17 son nuevos (2 duplicados del propio escenario) y 4 participaciones creadas. Repetido: todo duplicado y 0 escrituras.
- **Escenario `no-identificados`:**
  - vincular → 200; vincular de nuevo → 409 `PARTICIPANTE_YA_IDENTIFICADO`;
  - vincular a un estudiante de otra asignatura → 422 `ESTUDIANTE_NO_MATRICULADO`;
  - auditoría `ParticipanteVinculado` sin correos.
- **Ingesta genérica** (Administrador): 1 duplicado y 1 rechazado `EVENTO_FUTURO`, además de un evento desordenado procesado correctamente.
- **Límite de 413:** un cuerpo de más de 256 KB → 413, **también con transferencia por fragmentos sin `Content-Length` en Kestrel** (cierra O7-1). Una reunión inexistente → 404.
- **Reproceso:** dos veces, la segunda sin escrituras.
- **Finalizar:** cierra la participación que quedaba abierta y ninguna salida queda después de `FinReal`. Un escenario dentro del margen de 15 min → 200.
- **Generador** con la semilla 42: repetido → todo duplicado.
- **Limpieza:** sesión, reunión, eventos, participaciones, vínculo y auditoría borrados en una transacción. Huella idéntica a la inicial, y los datos demo siguen en 26 eventos y 12 participaciones.

## Integridad y aislamiento
- **AulaCheckDB:**
  - la huella de `huella-datos.sql` es **idéntica** a la del inicio de la fase; la única línea nueva es `VinculosParticipante 0`;
  - 2 sesiones, 1 reunión, 26 eventos, 12 participaciones, 0 vínculos, 0 filas de auditoría y 0 datos [QA];
  - modo de recuperación FULL y 5 migraciones.
- **PRUEBAS:** sin cambios en objetos, **6 filas** ni archivos.
- **SQL Server:** bases, logins, configuración y servicios sin cambios.
- **Estado global:** 12 de las 13 comprobaciones sin cambios. **`Emulador5554` cambió: estaba en ejecución al empezar la fase y ahora no.**
  - Android Studio tampoco está en ejecución.
  - `adb` sigue activo desde las 21:05; el proceso que lo inició ya terminó.
  - Ningún script, salida ni temporal del proyecto contiene comandos de `adb`, `emulator`, `avdmanager` ni `qemu`, y el hook del proyecto los bloquea.
  - Todo indica que el emulador se cerró junto con Android Studio, fuera de AulaCheck. Coincide además con el aumento de la memoria libre a ~2,6 GB. **Pendiente de confirmación del usuario.** No se volvió a iniciar, conforme a la política.
- No quedan procesos de AulaCheck en ejecución, el puerto 5250 está libre y no hay secretos versionables.
- **Incidencias:** dos agentes se cortaron por el límite de uso; se reanudaron, y la ejecución de pruebas que quedó en curso terminó sola.

## Pendientes
Están registrados en [docs/pendientes.md](../pendientes.md), del P-01 al P-12. Los nuevos de esta fase son:
- P-10: deshacer una vinculación;
- P-11: eventos que lleguen con la asistencia ya procesada (Fase 8);
- P-12: webhook real de Zoom.
