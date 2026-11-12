# Fase 6 – Sesiones de clase, reglas, recurrencia y auditoría (informe técnico)

**Fecha:** 12-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) (Fase 6 y sus precisiones) · **Modelo:** [docs/modelo-datos.md](../modelo-datos.md) · **QA:** [fase-6-resultados](../qa/fase-6-resultados.md)

**Alcance según `docs/plan-desarrollo.md`:** "Sesiones y reglas", verificado con "Pruebas de transiciones". Incluye las decisiones funcionales que agregó el usuario al autorizar la fase: recurrencia, parámetros por asignatura, auditoría, inicio y fin solo manuales, y conflictos de horario.

**Fuera de esta fase:**
- el cálculo de asistencia (Fase 8);
- Zoom (Fase 7);
- la mitigación de enumeración (ADR 0003).

## Funcionalidades implementadas
1. **Crear sesiones** en asignaturas activas.
   - Duración de 15 a 480 min, inicio futuro y fechas UTC con zona obligatoria.
2. **Consultar** con paginación y filtros (`asignaturaId`, `estado`, `desde`/`hasta` y `serieId`). El alcance depende del rol.
3. **Editar** solo en `Programada`.
   - Sin cambios efectivos responde 200 y no se audita.
   - `null` en los parámetros vuelve a copiar los predeterminados.
4. **Iniciar y finalizar** manualmente. Las horas reales las fija el servidor.
   - Ventana de inicio: desde 60 min antes del inicio programado hasta el fin programado.
   - Un docente no puede tener dos sesiones en curso.
5. **Cancelar** solo desde `Programada`, con un motivo opcional.
6. **Recurrencia:** por días de la semana y una hora local (America/Tegucigalpa).
   - Límites: 183 días y 100 sesiones por solicitud.
   - Todo o nada ante conflictos. Una solicitud repetida responde 409, sin duplicados.
   - Las sesiones quedan independientes, agrupadas por un `serieId`.
7. **Parámetros de asistencia:**
   - valores predeterminados por asignatura (Administrador);
   - una copia por sesión, que puede personalizarse;
   - cambiar los predeterminados no altera las sesiones existentes.
8. **Auditoría:** Creada, Modificada, Iniciada, Finalizada y Cancelada.
   - Registra usuario, acción, sesión, fecha UTC y un detalle JSON sin datos personales.
   - Se guarda en la misma transacción que la operación.
9. **Sin procesos automáticos:** ningún servicio programado cambia estados.

## Transiciones
```
Programada ──iniciar──▶ EnCurso ──finalizar──▶ Finalizada ──(Fase 8)──▶ Procesada
     └──cancelar──▶ Cancelada
```
- Cualquier otra transición responde **409 `TRANSICION_NO_PERMITIDA`** con `estadoActual`, sin cambios. Las 20 combinaciones de estado × acción están probadas.
- Las solicitudes repetidas responden 409: no son idempotentes a propósito. Entre solicitudes simultáneas, exactamente una tiene éxito.
- El conflicto de estado (409) se evalúa antes que las reglas 422.

## Endpoints y permisos
| Endpoint | Administrador | Docente | Estudiante |
|---|---|---|---|
| `GET /api/sesiones`, `GET /api/sesiones/{id}` | todas | las suyas (ajena → 404) | con matrícula activa (sin ella → 404) |
| `POST /api/asignaturas/{id}/sesiones` y `.../recurrentes` | ✅ | las suyas | 403 |
| `PUT /api/sesiones/{id}`; `POST .../iniciar`, `.../finalizar`, `.../cancelar` | ✅ | las suyas | 403 |
| `GET /api/sesiones/{id}/auditoria` | ✅ | las suyas | 403 |
| `GET /api/auditoria/sesiones` (paginado, con filtros) | ✅ | 403 | 403 |
| `GET /api/asignaturas/{id}/parametros-asistencia` | ✅ | las suyas | 403 |
| `PUT /api/asignaturas/{id}/parametros-asistencia` | ✅ | 403 | 403 |

- Se mantienen el JWT, la validación de usuarios activos, la revocación y el RBAC de las fases anteriores. Anónimo → 401.
- `AsignaturaDto` agrega los 2 parámetros predeterminados (cambio aditivo).
- Swagger está documentado.

## Concurrencia y consistencia
- **Serialización por docente:** cada escritura sobre las sesiones de un docente usa una transacción con `sp_getapplock` `AulaCheck:Sesiones:Docente:{id}` y espera hasta 10 s. Si se agota, responde 409 `OPERACION_CONCURRENTE`.
  - Dentro del bloqueo se releen la asignatura y la sesión, y se comprueban los conflictos de horario, la regla de una sola sesión en curso y el cambio de docente.
- **Transiciones atómicas:** `UPDATE … WHERE Estado = @esperado`. La operación y su auditoría se guardan en la misma transacción.
- **Respaldo en la base:** el índice único filtrado `UX_SesionesClase_Asignatura_Inicio`. Un 2601 se traduce a 409 `CONFLICTO_HORARIO`.
- **Reintentos de EF:** la transacción se abre dentro de la estrategia de reintentos. Si el reintento repite una operación ya confirmada, responde 409; nunca crea un duplicado.

## Modelo de datos y migración
Migración **`20261112132117_Fase6SesionesYAuditoria`**: aditiva y aplicada solo en AulaCheckDB. El destino se verificó con `db-update.ps1 -WhatIf` (`.` / `AulaCheckDB` / Windows).

| Cambio | Justificación |
|---|---|
| `Asignaturas` + `ToleranciaMinutosPredeterminada` (10, CHECK 0–60) y `PorcentajeMinimoPredeterminado` (75, CHECK 0–100) | Valores predeterminados por asignatura |
| CHECK de `SesionesClase.Estado` + `Cancelada` (drop y create; solo amplía) | Estado de cancelación |
| `SesionesClase` + `ParametrosPersonalizados` (bit) y `SerieId` (GUID NULL, con índice) | Origen de los parámetros y agrupación de la recurrencia |
| `UX_SesionesClase_Asignatura_Inicio`, filtrado sin canceladas | Sin duplicados, garantizado por la base |
| Tabla `academico.AuditoriaSesiones`, con FK NO ACTION a la sesión y al usuario e índices | Auditoría |

- No hay ALTER COLUMN, UPDATE, DELETE ni TRUNCATE.
- Las 4 asignaturas existentes (incluida la importada por CanvasSimulator) reciben 10/75. Las 2 sesiones demo no cambian.
- Script de revisión: `database/migraciones/0004_Fase6SesionesYAuditoria.sql`.
- Configuración nueva: `Sesiones:ZonaHoraria` (America/Tegucigalpa) y `Sesiones:MinutosAnticipacionInicio` (60), validadas al arrancar.

## Defectos y observaciones
| Id | Descripción | Estado |
|---|---|---|
| D6-1 (media) | Cancelar o finalizar respondía 200 si la asignatura cambiaba de docente mientras esperaba el bloqueo, y la auditoría quedaba a nombre del docente anterior | **Corregido**: 409 `OPERACION_CONCURRENTE` en las 6 operaciones. Hay regresión |
| O6-1 | Ante un 409 por la pérdida del acuse del COMMIT, el texto afirmaba que no se había creado nada | **Corregida**: el texto ahora pide consultar antes de reintentar |
| O6-2, O6-3, O6-4 | `PUT` sin parámetros vuelve a los predeterminados; una sesión vencida solo se cancela; orden de los 422 al iniciar | Documentadas como precisiones del contrato |
| O6-5 | Reasignar el docente de una asignatura no reubica sus sesiones | Limitación conocida, fuera de alcance |
| O6-6 | Identidades consumidas por las pruebas | Informativa |
| Entorno | Con < 1 GB de memoria libre, SQL Server pagina y la suite de integración sufre tiempos de espera. Ocurrió en 2 ejecuciones de QA, descartadas con evidencia | De entorno (igual que O5-9). Con ~1,8 GB, la suite completa pasa |

## Agentes
| Agente | Trabajo |
|---|---|
| Arquitecto | Contrato y precisiones, modelo, líneas base, decisiones (orden 409/422, rangos, todo o nada, copia de parámetros), verificación en vivo, integridad, informe y commit |
| backend-dev | Dominio, servicios, generador de recurrencia, conflictos, serialización, endpoints, Swagger; D6-1 y O6-1 |
| sql-specialist | Mapeo, migración aditiva verificada, script 0004, huella y verificación de estructura |
| qa-tester | 236 pruebas nuevas o actualizadas: unitarias, de base de datos, de permisos y E2E de transiciones, recurrencia, conflictos, auditoría, fallos forzados y concurrencia real; regresión |
| integration-specialist | No fue necesario: las sesiones no dependen de Zoom |

## Pruebas
- **Suite completa en una sola corrida:** **1745/1745** en 170 s, con 1,8 GB libres:
  - 756 unitarias;
  - 236 de base de datos;
  - 753 de integración y E2E.
  Compilación Release con 0 advertencias. Al empezar la fase eran 1509.
- **Cobertura de las 14 categorías exigidas.** Detalle en `docs/qa/fase-6-resultados.md`. Destaca:
  - **Concurrencia contra la base real:**
    - 10 inicios simultáneos → 1 × 200 y una sola auditoría;
    - 10 creaciones solapadas → 1 × 201;
    - 2 recurrencias que se pisan → una gana entera;
    - 2 sesiones del mismo docente → solo una queda en curso;
    - bloqueo retenido 20 s → 409 a los 10 s, solo para ese docente.
  - **Fallos forzados:** en la auditoría, el INSERT y el COMMIT → 500 sin cambios parciales.
  - **CanvasSimulator:** sesiones en DEMO-IS1. La sincronización de la Fase 5 sigue `Exitosa` y no toca las sesiones.

## Verificación en vivo del coordinador
API real en el puerto 5250, que estaba libre (comprobado antes del arranque).
- Script principal: 48 comprobaciones.
- Script de concurrencia: 4 comprobaciones; reemplazan a las 3 de concurrencia del script principal, que no recibieron ningún código de respuesta.

Resultados:
- **Permisos:** 401, 403 del Estudiante en las escrituras, en la auditoría y en los parámetros, y 404 en lo ajeno.
- **Validación:** creación con predeterminados 10/75; fecha sin zona → 400; inicio en el pasado → 422.
- **Conflictos:** en la misma asignatura y entre asignaturas del docente → 409; una sesión contigua (borde `[inicio, fin)`) → 201.
- **Recurrencia** de lunes y miércoles a las 19:00: genera las 4 sesiones a las **01:00Z del día siguiente**. Repetirla → 409, sin duplicados. 184 días → 400.
- **Edición:** con parámetros personalizados → 200. Un `PUT` sin cambios no audita.
- **Auditoría** `Creada,Modificada`, sin correos ni tokens.
- **Parámetros:** el Administrador los cambia a 15/80 y la sesión nueva toma 15/80; las existentes conservan 10/75. Al final se restauraron a 10/75.
- **Cancelación:** cancelar → 200; repetirla sin cuerpo → 409 con `estadoActual` `Cancelada`.
- **Ciclo real en DEMO-IS1** (importada de CanvasSimulator), con el reloj del servidor:
  - iniciar → `EnCurso`, con `InicioReal` igual a la hora actual;
  - iniciar de nuevo → 409; editar → 409 `SESION_NO_EDITABLE`; cancelar → 409;
  - finalizar → 200; finalizar de nuevo → 409;
  - auditoría `Creada,Iniciada,Finalizada`.
- **8 inicios simultáneos** (HttpClient en paralelo) → **1 × 200 y 7 × 409**, una sola auditoría `Iniciada`.
- **DELETE** de una asignatura con sesiones → 409.
- **Incidencias de la verificación:**
  - La primera versión del script lanzaba los inicios simultáneos con `Start-Job`, que no devolvió ningún código de respuesta. Se repitió con `HttpClient`, en verde.
  - 3 comparaciones fallaron por el formato decimal: la API devuelve `80.00` (decimal(5,2)) y el script esperaba `80`. No es un defecto.
- **Limpieza:** todas las sesiones `[VERIF]` y su auditoría se borraron en una transacción. Quedaron 2 sesiones y 0 filas de auditoría, y la huella es idéntica a la inicial.

## Integridad y aislamiento
- **AulaCheckDB:**
  - La huella de `huella-datos.sql` en las 14 tablas previas es **idéntica** a la del inicio de la fase. La única línea nueva es `AuditoriaSesiones 0`.
  - 4 asignaturas con 10/75; 15 estudiantes; 33 matrículas; 30 vínculos CanvasSimulator; 3 bitácoras; 11 usuarios; 2 sesiones demo; 0 datos [QA].
  - Modo de recuperación FULL; 4 migraciones.
- **PRUEBAS:** sin cambios en objetos, **6 filas** ni archivos.
- **SQL Server:** bases, logins, configuración y servicios sin cambios.
- **Estado global:** las 13 comprobaciones sin cambios (PATH, variables, certificados, SDK del sistema, Git, NuGet, Flutter, proyectos, servicios SQL, emulador y URL ACL).
- No quedan procesos de AulaCheck en ejecución, el puerto 5250 está libre y no hay secretos versionables.
- **Incidencias menores:**
  - Un comando de QA intentó escribir en `/tmp` y falló sin crear ningún archivo; se verificó.
  - Dos agentes se cortaron: uno por un error de red y otro por el límite de uso. Se reanudaron, y la ejecución de pruebas que había quedado en curso terminó sola.

## Pendiente de decisión del usuario
- La mitigación de enumeración de cuentas (ADR 0003).
- Las cuentas de usuario para los estudiantes importados.
- Reubicar las sesiones al reasignar el docente de una asignatura, si se necesita.
- La memoria del equipo: con menos de ~1 GB libre, las pruebas de integración sufren tiempos de espera.
