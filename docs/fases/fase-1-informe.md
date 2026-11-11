# Fase 1 – Esqueleto del backend (informe del coordinador)

**Fecha:** 10-nov-2026 · **SDK:** .NET 10.0.404 local · **Estado:** completada

## Alcance
API ASP.NET Core 10 organizada en capas, con OpenAPI/Swagger y `GET /health`. Solo HTTP en el puerto 5250.

## Decisión HTTPS
No se habilitó HTTPS. El único certificado de desarrollo del equipo es del usuario (`C07597E1…`, versión 2, no confiable). Habilitar HTTPS exigiría reutilizarlo o crear o confiar uno nuevo con `dotnet dev-certs`, y ambas opciones modifican el almacén global. El puerto 7250 queda reservado.

## Agentes
Los agentes de `.claude/agents/` se crearon en la Fase 0, después de iniciar la sesión, así que Claude Code no los tenía cargados. Se ejecutaron como subagentes generales que adoptaron el rol, leyendo su definición y sus reglas.

| Agente | Tareas realizadas |
|---|---|
| Arquitecto/coordinador | Verificó puertos y guardó la línea base global. Creó `AulaCheck.sln`, `Directory.Build.props`, `docs/contrato-api.md` y `scripts/run-api.ps1`. Ajustó `scripts/dotnet.ps1` para no dejar procesos de compilación residentes. Revisó el código, aclaró el contrato (Degraded → 503), verificó la ejecución real y el aislamiento, e hizo el commit |
| backend-dev | Creó 5 proyectos (Domain, Application, Infrastructure, Integrations, Api) con sus referencias. Agregó la entidad base, los enums de dominio, las extensiones de DI, `IntegrationOptions` (Simulated), `HealthController` + `HealthResponse`, OpenAPI y Swagger UI, y `launchSettings` solo HTTP 5250 |
| qa-tester | Creó `AulaCheck.UnitTests` (13 pruebas) y `AulaCheck.IntegrationTests` (16 pruebas, con TestServer en memoria). Escribió `docs/qa/fase-1-resultados.md`. No encontró defectos |

## Verificación
- `build`: 0 errores, 0 advertencias (con TreatWarningsAsErrors).
- `test`: 29/29 aprobadas (13 unitarias + 16 de integración).
- Ejecución real con `scripts/run-api.ps1`:
  - La API escuchó solo en `127.0.0.1:5250` y `[::1]:5250`.
  - Respuestas: `/health` → 200 JSON según contrato; `/openapi/v1.json` → 200 (OpenAPI 3.1.1); `/swagger/index.html` → 200; ruta inexistente → 404.
  - Se detuvieron solo los procesos propios (por PID) y no quedaron procesos de AulaCheck.

## Aislamiento (comparado con la línea base de inicio de fase)
Sin cambios en:
- PATH de usuario, certificados (My y Root), `dotnet` del sistema (8.0.426) y Git global.
- Bases de datos SQL (`master, model, msdb, PRUEBAS, tempdb`) y servicios SQL.
- Emulador del usuario, `C:\Proyectos`, `NuGet.Config` y `%USERPROFILE%\.dotnet`.
- Reservas de HTTP.sys.

Los paquetes NuGet de la fase quedaron en `.nuget/` dentro del proyecto. No se agregaron archivos a las cachés globales.

## Pendientes y observaciones para fases futuras
- Validar `Integrations:*Mode` al arrancar cuando existan otros modos además de `Simulated` (observación de QA).
- El título del documento OpenAPI es el predeterminado. Se puede personalizar en una fase futura.
- La versión del framework de pruebas es xUnit 2.9.3. Se puede evaluar xUnit v3 más adelante.
