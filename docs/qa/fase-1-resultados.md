# Resultados de QA – Fase 1

- **Fecha:** 10-nov-2026
- **Responsable:** agente qa-tester
- **Entorno:** SDK .NET local 10.0.404 (`C:\Proyectos\AulaCheck\.dotnet`, vía `scripts\dotnet.ps1`), runtime .NET 10.0.15, Windows 11.
- **Aislamiento:** la API se hospedó en memoria con `WebApplicationFactory<Program>` (TestServer). No se abrió ningún puerto, no se usó SQL Server, el emulador ni `dotnet dev-certs`.

## Proyectos de prueba

| Proyecto | Framework | Referencias |
|---|---|---|
| `backend/tests/AulaCheck.UnitTests` | xUnit 2.9.3 | Domain, Application, Infrastructure, Integrations |
| `backend/tests/AulaCheck.IntegrationTests` | xUnit 2.9.3 + Microsoft.AspNetCore.Mvc.Testing 10.0.15 | AulaCheck.Api |

Paquetes: `Microsoft.NET.Test.Sdk` 17.14.1, `xunit` 2.9.3, `xunit.runner.visualstudio` 3.1.4, `Microsoft.AspNetCore.Mvc.Testing` 10.0.15, `Microsoft.Extensions.Configuration` 10.0.15, `Microsoft.Extensions.DependencyInjection` 10.0.15.

Compilación: `scripts\dotnet.ps1 build AulaCheck.sln` → **0 advertencias, 0 errores**.

## Pruebas unitarias (AulaCheck.UnitTests)

| Prueba | Resultado |
|---|---|
| `DomainEnumsTests.RolUsuario_TieneExactamenteLosValoresEsperados` (Docente=1, Estudiante=2) | Aprobada |
| `DomainEnumsTests.EstadoAsistencia_TieneExactamenteLosValoresEsperados` (Presente=1, Tarde=2, Ausente=3, Justificado=4) | Aprobada |
| `DomainEnumsTests.EstadoSesion_TieneExactamenteLosValoresEsperados` (Programada=1, EnCurso=2, Finalizada=3, Procesada=4) | Aprobada |
| `DomainEnumsTests.Enums_NoUsanCeroComoValorValido` (3 casos: RolUsuario, EstadoAsistencia, EstadoSesion) | Aprobada (3/3) |
| `IntegrationOptionsTests.SectionName_EsIntegrations` | Aprobada |
| `IntegrationOptionsTests.ValoresPorDefecto_SonSimulated` | Aprobada |
| `IntegrationOptionsTests.AddIntegrations_EnlazaLaSeccionDeConfiguracion` | Aprobada |
| `IntegrationOptionsTests.AddIntegrations_SinSeccion_ConservaLosValoresPorDefecto` | Aprobada |
| `DependencyInjectionTests.AddApplication_SePuedeInvocarYDevuelveLaMismaColeccion` | Aprobada |
| `DependencyInjectionTests.AddInfrastructure_SePuedeInvocarYDevuelveLaMismaColeccion` | Aprobada |
| `DependencyInjectionTests.AddInfrastructure_ConConfiguracionNula_LanzaArgumentNullException` | Aprobada |

## Pruebas de integración (AulaCheck.IntegrationTests)

| Prueba | Resultado |
|---|---|
| `HealthEndpointTests.GetHealth_Devuelve200ConJson` | Aprobada |
| `HealthEndpointTests.GetHealth_CuerpoCumpleElContrato` (status, service, version 0.1.0, environment, timestampUtc UTC y reciente, integraciones Simulated con "no hay integración real", check `self` Healthy) | Aprobada |
| `HealthEndpointTests.GetHealth_PropiedadesEnCamelCase` | Aprobada |
| `HealthEndpointTests.GetHealth_ConChequeoUnhealthy_Devuelve503` | Aprobada |
| `HealthEndpointTests.GetHealth_ConChequeoDegraded_Devuelve503YStatusDegraded` | Aprobada |
| `HealthEndpointTests.GetHealth_ReflejaLaConfiguracionDeIntegrations` | Aprobada |
| `HealthEndpointTests.GetHealth_PorHttp_NoRedirigeAHttps` | Aprobada |
| `DocumentationAndRoutingTests.OpenApi_EnDevelopment_Devuelve200EIncluyeHealth` | Aprobada |
| `DocumentationAndRoutingTests.SwaggerUi_EnDevelopment_Devuelve200ConHtml` (`/swagger`, `/swagger/index.html`) | Aprobada (2/2) |
| `DocumentationAndRoutingTests.Documentacion_EnProduction_Devuelve404` (`/openapi/v1.json`, `/swagger`, `/swagger/index.html`) | Aprobada (3/3) |
| `DocumentationAndRoutingTests.Health_EnProduction_ReportaElEntorno` | Aprobada |
| `DocumentationAndRoutingTests.RutaInexistente_Devuelve404` | Aprobada |
| `DocumentationAndRoutingTests.RutaInexistente_ConAcceptJson_DevuelveProblemJson` | Aprobada |

## Totales

| Proyecto | Total | Aprobadas | Fallidas | Omitidas |
|---|---|---|---|---|
| AulaCheck.UnitTests | 13 | 13 | 0 | 0 |
| AulaCheck.IntegrationTests | 16 | 16 | 0 | 0 |
| **Total** | **29** | **29** | **0** | **0** |

## Defectos encontrados

Ninguno.

## Observaciones

1. **Ruta inexistente:** `GET /ruta-que-no-existe` devuelve 404 con `Content-Type: application/problem+json` (incluso sin cabecera `Accept`), conforme al contrato. Cuerpo observado: `{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"..."}`.
2. **Estado Degraded:** con un chequeo `Degraded`, `/health` responde **503** y `status: "Degraded"` (la implementación responde 200 solo con `Healthy`). El contrato dice "503 si algún chequeo falla" sin precisar el caso Degraded; se sugiere al arquitecto aclararlo en `docs/contrato-api.md`.
3. **Modo de integraciones:** `/health` refleja literalmente cualquier valor de `Integrations:CanvasMode`/`ZoomMode`, aunque la descripción sigue diciendo "Simulador de ... (no hay integración real)". Hoy no es un defecto (solo existe `Simulated`), pero no hay validación del valor configurado; conviene validarlo (p. ej. `ValidateOnStart`) cuando se agreguen otros modos.
4. **Swagger:** `/swagger` y `/swagger/index.html` responden HTML en Development (el cliente de prueba sigue redirecciones); en Production ambos, y `/openapi/v1.json`, responden 404.
5. **HTTPS:** una petición HTTP a `/health` responde 200 sin `Location`, es decir, no hay redirección 307/308 a HTTPS.
