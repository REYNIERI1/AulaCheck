# Fase 4 – Sesiones seguras y gestión académica (informe técnico)

**Fecha:** 12-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) (Fase 4 partes A y B) · **Decisión de seguridad:** [ADR 0003](../decisiones/0003-sesiones-revocacion-y-enumeracion.md) · **QA:** [fase-4a](../qa/fase-4a-resultados.md), [fase-4b](../qa/fase-4b-resultados.md) · **Guía Flutter:** [flutter-autenticacion.md](../integracion/flutter-autenticacion.md)

**Alcance según `docs/plan-desarrollo.md`:** "CRUD de asignaturas, estudiantes y matrículas", más las correcciones previas que pidió el usuario. No se agregaron cuentas de usuario, sesiones de clase ni la mitigación de enumeración (esta última solo se propone).

## Parte A – Usuarios desactivados, cierre de sesión y revocación
- **Validación de cada petición autenticada** contra la base: usuario existente y activo, sello de seguridad (`sst`) vigente y `jti` no revocado. Si alguna falla, responde 401 (el mismo ProblemDetails de siempre) en **todos** los endpoints protegidos.
- `POST /api/auth/logout` (revoca el token actual) y `POST /api/auth/logout-all` (rota el sello y revoca todos los tokens del usuario).
- **La revocación persiste** porque vive en la base. Se verificó en vivo con un reinicio real del proceso de la API.
- **Fallo de la base durante la validación:** responde 500, nunca 401.
- Los endpoints anónimos y las rutas inexistentes no consultan la base.
- **Concurrencia:** la revocación es idempotente y atómica (`INSERT … WHERE NOT EXISTS` con `UPDLOCK, HOLDLOCK`) y `logout-all` es atómico.
- **Guía de Flutter** actualizada con login, logout, logout-all, expiración, revocación y una tabla de cómo tratar 401, 403, 429 y 5xx.

## Parte B – Gestión académica (CRUD)
| Endpoint | Rol |
|---|---|
| `GET /api/docentes` | Administrador |
| `GET /api/asignaturas` · `GET /api/asignaturas/{id}` | Administrador · Docente (solo las suyas; una ajena → 404) |
| `POST` · `PUT` · `PATCH .../estado` · `DELETE /api/asignaturas[/{id}]` | Administrador |
| `GET /api/estudiantes` · `GET /api/estudiantes/{id}` | Administrador |
| `POST` · `PUT` · `PATCH .../estado` · `DELETE /api/estudiantes[/{id}]` | Administrador |
| `GET /api/asignaturas/{id}/matriculas` | Administrador · Docente (dueño) |
| `POST /api/asignaturas/{id}/matriculas` (201 si es nueva · 200 si se reactiva) · `PATCH .../matriculas/{estudianteId}` | Administrador |

Detalles:
- Listados paginados con búsqueda literal (los comodines se escapan).
- Errores: 400 (mensajes en español), 404, 409 (duplicados o dependencias) y 422 (reglas de negocio).
- Borrado: el DELETE físico solo se permite si no hay dependencias. Las matrículas no se borran: se retiran.
- Desactivar un estudiante desactiva también su usuario vinculado, en la misma transacción, y su token deja de servir de inmediato.
- Los endpoints de la Fase 3 (`/me/...`) siguen igual.

## Migración
| Migración | Contenido | Verificación |
|---|---|---|
| `20261112001450_Fase4SesionesYRevocacion` | `Usuarios.SelloSeguridad` (NOT NULL, default NEWID()) y la tabla `seguridad.TokensRevocados` con `UX_TokensRevocados_Jti` y 2 índices | Destino verificado (`.` / `AulaCheckDB` / Windows) con `-WhatIf`. `Up` sin operaciones destructivas. Huella de los datos existentes idéntica; 11 sellos distintos |

La parte B no necesitó cambios de esquema.

## Defectos
| Id | Descripción | Estado |
|---|---|---|
| D-05 | Logouts simultáneos: EF registraba errores de nivel Error con el `jti` | Corregido (inserción atómica). Regresión: 16 logouts simultáneos, 0 errores en el log |
| O-1 | Una ruta inexistente con token consultaba la base (y daba 500 si la base estaba caída) | Corregido (404 sin consultas) |
| O-3 | El `jti` no se normalizaba igual al consultar que al revocar | Corregido |
| D-B1 | Datos personales (número de cuenta, nombre, correo) en los logs Trace por el `ToString()` de los records | Corregido (enmascarado, incluidos los records de usuarios de la Fase 3). Hay regresión |
| D-B2 | Errores 400 en inglés y con tipos .NET | Corregido (mensajes en español, sin detalles internos). 22 casos de regresión |
| O-B2 | El constructor de Asignatura no validaba el docente | Corregido |
| Intermitente | 1 fallo en DatabaseTests en la primera corrida del coordinador | **Explicado:** Windows paginó a disco la memoria de SQL Server ("paged out" en su registro de errores) y un comando superó los 30 s. No es un defecto de producción. Las pruebas ahora usan tiempos de espera holgados, diagnóstico automático y limpieza sin cascadas. Validado con 6 corridas completas en verde |

**Observaciones aceptadas y documentadas en el contrato:**
- Con el nivel Debug de EF activado, `SaveChangesFailed` puede mostrar el valor duplicado (O-B1).
- Con los logs de hosting en Information, el texto de `?buscar=` aparece en la URL registrada (O-B7). La configuración entregada no lo registra.
- 415 sin `Content-Type` y orden alfabético según la intercalación de la base.

## Agentes
| Agente | Trabajo |
|---|---|
| Arquitecto | Contrato de las partes A y B y sus precisiones; líneas base; revisión del código y de la migración; aplicación verificada de la migración; decisiones (Location, bloqueos del DELETE, no bajar `CommandError` sin evidencia); ADR 0003; análisis del fallo intermitente; verificación en vivo con reinicio real; integridad; commit |
| backend-dev | Validación de sesión, logout y logout-all; CRUD (servicios, repositorios, controladores); D-05, O-1, O-3, D-B1, D-B2 y O-B2 |
| sql-specialist | Mapeo del sello y de TokensRevocados, migración y script 0003, huella y verificación; `SaveChangesFailed` bajado a Debug |
| integration-specialist | Guía de Flutter del ciclo de vida de la sesión y sus observaciones al contrato |
| qa-tester | 709 pruebas nuevas o actualizadas; análisis de 46 fallos previos; E2E de revocación, reinicio, concurrencia, desactivación y CRUD; análisis de logs; diagnóstico y corrección del fallo intermitente |

## Pruebas
- **Suite completa:** **1211/1211** (476 unitarias, 182 de base de datos y 553 de integración y E2E). Compilación Release con 0 advertencias. 6 corridas consecutivas en verde.
- **Verificación en vivo del coordinador** (22 comprobaciones, todas OK):
  - logout → token revocado; **reinicio real del proceso** → sigue revocado, y otro token del mismo usuario sigue válido;
  - un logout repetido da 401;
  - 401 y 403 por rol; ruta inexistente → 404;
  - CRUD completo: 201 con Location, 409 por duplicado, matricular, retirar y reactivar (200), DELETE con dependencias → 409;
  - 400 en español; búsqueda;
  - ningún JSON con hash ni sello.
- **Incidencia de la verificación:** la limpieza del script del coordinador falló una vez por `QUOTED_IDENTIFIER` (índice filtrado). La transacción se revirtió completa, se repitió corregida y quedaron 0 filas temporales.

## Integridad y aislamiento
- **AulaCheckDB:** huella idéntica a la del inicio de la fase en las 13 tablas previas. TokensRevocados con 0 filas. 11 usuarios activos, 0 bloqueados, 11 sellos distintos, 0 filas [QA]. Modo de recuperación FULL y 3 migraciones.
- **PRUEBAS:** sin cambios en objetos, fechas, **6 filas** ni archivos. Bases, logins, configuración y servicios de SQL Server sin cambios.
- **Estado global:** las 13 comprobaciones sin cambios. No quedan procesos de AulaCheck en ejecución ni secretos versionables.
- **Incidencias menores:**
  - Dos veces, un agente creó y borró en el mismo instante un archivo vacío en `/tmp`.
  - Las pruebas de la parte A hicieron consultas de solo lectura contra AulaCheckDB antes de que existieran los fakes.
  - QA usó, dentro de AulaCheckDB, un bloqueo controlado de 40 s con ROLLBACK para validar la corrección del intermitente.

## Pendiente de decisión del usuario
- La mitigación de enumeración de cuentas (ADR 0003, sección 2).
- Las cuentas de usuario para estudiantes nuevos, y el refresh token (fuera del alcance de esta fase).
