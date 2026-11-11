# Plan de desarrollo – AulaCheck

## 1. Diagnóstico del entorno (10-nov-2026)

| Herramienta | Estado | Detalle |
|---|---|---|
| Flutter / Dart | OK | Flutter 3.47.5 stable, Dart 3.13.4 |
| Android SDK | OK | API 36 y 37, build-tools 36/37, licencias aceptadas |
| JDK | OK | OpenJDK 25 incluido en Android Studio |
| .NET SDK | Local | Sistema: 8.0.426 (sin tocar). AulaCheck: SDK 10 local en `.dotnet/` |
| SQL Server | OK | SQL Server 2025 (17.0) Enterprise Evaluation, instancia `MSSQLSERVER`, autenticación Windows. La evaluación vence el 15-abr-2027 |
| SSMS | OK | SSMS 22 |
| Git | OK | 2.55 |

## 2. Arquitectura

```
[App Flutter Android] --REST/JSON + JWT--> [ASP.NET Core Web API :5250] --EF Core--> [SQL Server / AulaCheckDB]
                                                    │
                                      Puertos de integración (interfaces)
                                    ┌───────────────┴───────────────┐
                            ICanvasProvider                 IMeetingEventSource
                                    │                               │
                        SimulatedCanvasProvider          SimulatedZoomProvider
                        (hoy, datos JSON)                (hoy, escenarios)
                        CanvasApiProvider (futuro)       ZoomWebhookAdapter (futuro)
```

Backend: Clean Architecture simplificada.
- **Domain**: entidades y motor de asistencia (lógica pura).
- **Application**: casos de uso, DTOs, validación y puertos.
- **Infrastructure**: EF Core, SQL Server, JWT, BCrypt.
- **Integrations**: simuladores de Canvas y Zoom.
- **Api**: controladores, Swagger y autorización por rol.

Los simuladores publican eventos normalizados (`ParticipantJoined` / `ParticipantLeft`) hacia un endpoint de ingesta idempotente. El motor de asistencia solo conoce esos eventos.

Flutter: estructura por features, con Riverpod, Dio, go_router, flutter_secure_storage y fl_chart.

### Motor de asistencia
1. Une los intervalos de conexión de cada estudiante, recortados al horario de la sesión (las reconexiones se fusionan y se cuentan).
2. Calcula el % de conexión: minutos conectados ÷ duración de la sesión.
3. Si el % es menor que `PorcentajeMinimo`, el estado es **Ausente**.
4. Si la primera entrada es posterior a inicio + `ToleranciaMin`, el estado es **Tarde**.
5. En otro caso, el estado es **Presente**.
6. El docente puede ajustar manualmente a **Justificado**, y el cambio queda en auditoría.

Los participantes se emparejan con los estudiantes por correo institucional. Los que no se emparejan se reportan como "no identificados".

## 3. Módulos
Autenticación y roles · Gestión académica · Sesiones virtuales · Simulador Canvas · Simulador Zoom · Asistencia · Dashboard docente · Reportes e historial · Perfil del estudiante.

## 4. Modelo de datos
| Tabla | Campos principales |
|---|---|
| Usuarios | Id, Email (único), PasswordHash, NombreCompleto, Rol, Activo, CreadoEn |
| Estudiantes | Id, UsuarioId (FK, nulo), NumeroCuenta (único), Email, Nombre, ExternalCanvasId |
| Asignaturas | Id, Codigo, Nombre, Seccion, Periodo, DocenteId, ExternalCanvasId, Fuente |
| Matriculas | Id, AsignaturaId, EstudianteId, Estado, FechaMatricula; único (Asignatura, Estudiante) |
| Sesiones | Id, AsignaturaId, Titulo, InicioProgramado, FinProgramado, InicioReal, FinReal, Estado, ToleranciaMin, PorcentajeMinimo, ExternalMeetingId, Proveedor |
| EventosParticipante | Id, SesionId, ExternalParticipantId, NombreMostrado, Email, TipoEvento, OcurridoEn, EstudianteId (nulo), Fuente, ClaveIdempotencia (única), RecibidoEn |
| RegistrosAsistencia | Id, SesionId, EstudianteId, PrimeraEntrada, UltimaSalida, MinutosConectado, PorcentajeConexion, Reconexiones, Estado, EsManual, Observacion, CalculadoEn; único (Sesión, Estudiante) |
| AjustesAsistencia | Id, RegistroId, EstadoAnterior, EstadoNuevo, Motivo, UsuarioId, Fecha |
| SincronizacionesIntegracion | Id, Proveedor, Tipo, Inicio, Fin, Resultado, Detalle |

## 5. Fases
| Fase | Entregable | Verificación |
|---|---|---|
| 0 | Entorno aislado, CLAUDE.md, agentes, .NET 10 local, dotnet-ef local, Git | SDK local 10 y sistema 8 sin cambios; primer commit |
| 1 | Esqueleto backend, Swagger, `/health` en el puerto 5250 | build OK, `/health` responde 200 |
| 2 | Entidades, migración inicial, seed (requiere autorización para crear `AulaCheckDB`) | Tablas y conteos en SSMS |
| 3 | Autenticación JWT y roles | Pruebas 200/401/403 |
| 4 | CRUD de asignaturas, estudiantes y matrículas | Pruebas de integración |
| 5 | Simulador Canvas, adaptador y sincronización | Sincronización idempotente |
| 6 | Sesiones y reglas | Pruebas de transiciones |
| 7 | Simulador Zoom e ingesta | Escenarios guardados, idempotencia, emparejamiento |
| 8 | Motor de asistencia y ajuste manual | Batería de pruebas unitarias |
| 9 | Reportes, historial y CSV | Pruebas con datos conocidos |
| 10 | Flutter base: login y navegación por rol | Pruebas de widgets; prueba en un AVD exclusivo (requiere autorización) |
| 11 | Flutter docente: asignaturas, sesiones, simulador, dashboard | Prueba manual guiada |
| 12 | Flutter: reportes y perfil del estudiante | Pruebas de widgets y prueba manual |
| 13 | QA final, guion de demo, APK, documentación | Prueba de punta a punta |
