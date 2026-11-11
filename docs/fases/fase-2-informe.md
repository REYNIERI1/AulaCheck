# Fase 2 – Base de datos AulaCheckDB (informe del coordinador)

**Fecha:** 11-nov-2026 · **Estado:** completada · **Modelo:** [docs/modelo-datos.md](../modelo-datos.md) · **QA:** [docs/qa/fase-2-resultados.md](../qa/fase-2-resultados.md)

## Resultado
- Se creó **AulaCheckDB** en la instancia local `MSSQLSERVER` (autenticación de Windows), con EF Core 10.0.15.
- Tiene 13 tablas en 3 esquemas (`seguridad`, `academico`, `integracion`), 15 FK, 17 CHECK y 15 índices únicos (uno filtrado).

## Migraciones
| Migración | Destino verificado | Resultado |
|---|---|---|
| `20261111061910_InicialAulaCheck` | Servidor `.`, base `AulaCheckDB`, autenticación Windows (`scripts/db-update.ps1`, verificado primero con `-WhatIf`) | Aplicada. La 2.ª ejecución no aplicó cambios ni duplicó datos |

El script SQL de revisión está en `database/migraciones/0001_InicialAulaCheck.sql`. Incluye una guarda `DB_NAME() = 'AulaCheckDB'` y no contiene DROP, DELETE ni TRUNCATE.

## Datos demo (ficticios)
| Tabla | Filas |
|---|---|
| Usuarios | 10 |
| Docentes | 2 |
| Estudiantes | 10 |
| Asignaturas | 3 |
| Matrículas | 22 |
| Sesiones | 2 |
| Participaciones | 12 |
| Reuniones | 1 |
| Eventos | 26 |
| Vínculos | 13 |
| Asistencias, Ajustes y Sincronizaciones | 0 |

- Nombres con el prefijo `[DEMO]`, correos `@demo.aulacheck.test` y contraseñas solo como hash PBKDF2 (ver `database/seed/README.md`).
- Reingresos: DEMO-0002 tiene 3 intervalos; DEMO-0003 y DEMO-0008 tienen 2; DEMO-0007 no se conectó.
- Hay 2 eventos de un participante simulado no identificado.

## Agentes
| Agente | Tareas |
|---|---|
| Arquitecto | Diseñó el modelo (`docs/modelo-datos.md`). Creó `scripts/db-update.ps1` (verifica el destino) y `scripts/sql-snapshot.ps1` (huella de solo lectura). Revisó el script SQL, aplicó y verificó la migración, comprobó el aislamiento e hizo el commit |
| backend-dev | Creó 13 entidades de dominio con reglas (`Entity<TId>`), 4 enums, `IPasswordHasher` + `PasswordHasherService` (PBKDF2) y la configuración de la conexión y la siembra |
| sql-specialist | Creó el DbContext, 13 configuraciones, `AddPersistence` (con una guarda que exige `AulaCheckDB` e Integrated Security), `DemoDataSeeder` idempotente, la migración, el script SQL y el SQL de verificación |
| qa-tester | Escribió 184 pruebas nuevas (116 de base de datos en transacciones con rollback y 68 unitarias de dominio y hash). Reportó los defectos D-01 y D-02 |

## Pruebas
213/213 aprobadas:

| Proyecto | Pruebas |
|---|---|
| Unitarias | 81 |
| Integración API | 16 |
| Base de datos | 116 |

La compilación Release terminó con 0 advertencias. Los conteos de AulaCheckDB fueron idénticos antes y después de las pruebas.

## Aislamiento
- **PRUEBAS sigue intacta:** misma fila en `sys.databases` (creación 2026-10-24, FULL, compatibilidad 170), mismos objetos y fechas de modificación (`dbo.Usuarios`, su PK), mismas 6 filas y mismos archivos.
- **Servidor:** sin cambios en logins, `sys.configurations` ni servicios SQL. La única base nueva es `AulaCheckDB`.
- **Equipo:** sin cambios en el PATH, los certificados, Git global, NuGet.Config, el emulador ni `C:\Proyectos`. No quedan procesos de AulaCheck en ejecución.
- **Nota:** la marca de tiempo de `%USERPROFILE%\.dotnet\TelemetryStorageService` cambió porque las verificaciones del coordinador ejecutaron `dotnet --version` con el dotnet **del sistema**. No es un cambio de configuración. En adelante la versión se obtiene sin ejecutarlo.
- La API se ejecutó en el puerto 5250 para la revisión del usuario y se detuvo con su autorización (solo los procesos propios).

## Pendientes (no bloqueantes)
- **D-01 (media):** si dos estudiantes con el mismo `UsuarioId` están rastreados en el mismo DbContext, EF desvincula en silencio al primero. La base sí rechaza el duplicado. Se corregirá con validación en la capa de aplicación (Fase 3/4), y la prueba de caracterización se invertirá.
- **D-02 (baja):** los CHECK de enums aceptan variantes en mayúsculas/minúsculas o con espacios al final, insertadas con SQL directo. EF las lee como el valor válido. Corrección opcional: un CHECK con intercalación binaria en una migración futura.
- **IDENTITY:** las pruebas con rollback consumen valores IDENTITY (habrá huecos en los Ids). No afecta la integridad, y no se ejecutó `DBCC CHECKIDENT`.
- **Recuperación:** `AulaCheckDB` heredó el modelo de recuperación FULL de `model`. Para desarrollo convendría SIMPLE (solo afecta a AulaCheckDB). Queda pendiente de decisión.
