# Datos de demostración (ficticios) – AulaCheckDB

Los datos demo los siembra `DemoDataSeeder`
(`backend/src/AulaCheck.Infrastructure/Persistence/Seed/DemoDataSeeder.cs`) mediante `UseSeeding` / `UseAsyncSeeding` de EF Core.

## Todo es ficticio
- Todos los nombres empiezan con `[DEMO] ` y todos los correos usan el dominio reservado `@demo.aulacheck.test`.
- Los números de cuenta son `DEMO-0001…DEMO-0010` y los códigos de empleado `DEMO-D01`, `DEMO-D02`.
- Los datos externos son **SIMULADOS**. Proveedores `CanvasSimulator` y `ZoomSimulator`, con identificadores `SIM-…`. No existe ninguna integración real con Canvas ni con Zoom.

## Contraseña demo (solo desarrollo)
- Todos los usuarios demo comparten la contraseña **`Cambiar.Esta.Clave.Demo!1`** (constante `DemoDataSeeder.DemoPassword`).
- Es **solo para desarrollo local**. No debe usarse en ningún otro entorno.
- En la base se guarda **únicamente su hash** (PBKDF2, `PasswordHasher` de ASP.NET Core Identity), con una sal distinta para cada usuario. La contraseña nunca se guarda en texto plano.

| Rol | Correo de acceso |
|---|---|
| Docente | `docente01@demo.aulacheck.test`, `docente02@demo.aulacheck.test` |
| Estudiante | `estudiante01@demo.aulacheck.test` … `estudiante08@demo.aulacheck.test` |
| Administrador | `admin@demo.aulacheck.test` ("[DEMO] Administrador"; desde la Fase 3) |

`estudiante09` y `estudiante10` existen como estudiantes, pero **no tienen usuario**.
El administrador demo **no tiene** ficha de docente ni de estudiante.

## Contenido
| Tabla | Filas | Detalle |
|---|---|---|
| `seguridad.Usuarios` | 11 | 2 docentes, 8 estudiantes y 1 administrador |
| `academico.Docentes` | 2 | |
| `academico.Estudiantes` | 10 | 8 con usuario y 2 sin usuario |
| `academico.Asignaturas` | 3 | `DEMO-PM1`, `DEMO-BD1`, `DEMO-RED`; sección `DEMO`, periodo `2026-III` |
| `academico.Matriculas` | 22 | PM1: 9, BD1: 6, RED: 7 |
| `academico.SesionesClase` | 2 | En PM1: 1 **Finalizada** (2026-11-09 14:00–15:30 UTC) y 1 **Programada** (2026-11-23 14:00–15:30 UTC) |
| `academico.Participaciones` | 12 | Solo en la sesión Finalizada (detalle abajo) |
| `academico.Asistencias` | 0 | La calculará el motor de asistencia (Fase 8) |
| `integracion.ReunionesVirtuales` | 1 | `ZoomSimulator` / `SIM-ZOOM-DEMO-PM1-S01` |
| `integracion.EventosParticipante` | 26 | 24 de estudiantes identificados (Ingreso/Salida) y 2 de un invitado no identificado |
| `integracion.VinculosExternos` | 13 | `CanvasSimulator`: 3 asignaturas (`SIM-CANVAS-COURSE-1001…`) y 10 estudiantes (`SIM-CANVAS-USER-2001…`) |
| `integracion.Sincronizaciones` | 0 | |

### Sesión Finalizada: intervalos de conexión (minutos desde las 14:00 UTC)
| Estudiante | Intervalos | Caso |
|---|---|---|
| DEMO-0001 | 1–90 | Puntual |
| DEMO-0002 | 3–30, 35–60, 65–90 | **3 intervalos** (dos reingresos) |
| DEMO-0003 | 20–50, 55–90 | Llega tarde y tiene **2 intervalos** |
| DEMO-0004 | 0–89 | Puntual |
| DEMO-0005 | 25–90 | Llega tarde |
| DEMO-0006 | 5–40 | Se va temprano (bajo porcentaje de conexión) |
| DEMO-0007 | — | **No se conecta** |
| DEMO-0008 | 2–45, 50–90 | **2 intervalos** |
| DEMO-0009 | 4–90 | Sin usuario, pero matriculado y conectado |

Cada intervalo genera un evento `Ingreso` y uno `Salida` en `integracion.EventosParticipante`. Esos eventos tienen:
- `EstudianteId` asignado y `ProcesadoEnUtc` = 15:31 UTC.
- Una `ClaveIdempotencia` determinista: `ZoomSimulator:SIM-ZOOM-DEMO-PM1-S01:{IdParticipante}:{Tipo}:{yyyyMMddTHHmmssZ}`.

Además hay un participante **no identificado**, `SIM-P-9001` ("[DEMO] Invitado sin identificar", sin correo). Tiene `EstudianteId` NULL y está pendiente de procesar (`ProcesadoEnUtc` NULL).

## Cuándo y cómo se siembra
- Se activa solo con `Database:SeedDemoData=true`. Está en `appsettings.Development.json`; en `appsettings.json` es `false`.
- EF Core ejecuta la siembra al aplicar migraciones (`scripts\db-update.ps1`, que usa `dotnet ef database update`). La API no migra ni siembra al arrancar.
- **Idempotente** y en dos partes independientes. Ninguna modifica filas existentes:
  1. **Datos académicos** (todo lo anterior excepto el administrador): se omiten si ya existe algún usuario con correo `@demo.aulacheck.test` distinto de `admin@demo.aulacheck.test`.
  2. **Administrador demo**: se crea solo si no existe `admin@demo.aulacheck.test`, **aunque los datos académicos ya existan**. Así, en una base sembrada en la Fase 2, el siguiente `scripts\db-update.ps1` agrega únicamente el administrador.
- En una base vacía, los perfiles se crean con las sobrecargas `Docente(Usuario, …)` y `Estudiante(…, Usuario)`, que validan que el rol del usuario sea el correcto.
- Se guarda por etapas, porque cada etapa necesita los Ids IDENTITY de la anterior: usuarios → docentes y estudiantes → asignaturas → matrículas y sesiones → participaciones, reunión y vínculos → eventos.
  - Si ya hay una transacción activa (la de `Migrate`), las etapas usan esa transacción.
  - Si no la hay, abre una transacción propia con la estrategia de reintentos.
  - En ambos casos la siembra es todo o nada.
