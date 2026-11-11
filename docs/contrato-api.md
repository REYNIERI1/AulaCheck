# Contrato de la API – AulaCheck

Propiedad del arquitecto. Backend y Flutter **no** cambian este archivo por su cuenta.

- **URL base (desarrollo):** `http://localhost:5250`. Desde el emulador Android: `http://10.0.2.2:5250`.
- **HTTPS (puerto 7250):** reservado, pero **no habilitado** en la Fase 1. Usarlo requeriría crear o confiar un certificado de desarrollo en el almacén global del usuario (ver la política de aislamiento).
- **Formato:** JSON (UTF-8), propiedades en camelCase, fechas en ISO-8601 UTC.
- **Errores:** `application/problem+json` (RFC 9457 – ProblemDetails).
- **Documentación:**
  - OpenAPI: `GET /openapi/v1.json`
  - Swagger UI: `GET /swagger` (solo en el entorno Development)

## Fase 1

### `GET /health`
Estado del servicio. Es anónimo y no depende de la base de datos (todavía no existe).

**200 OK** si todo está sano. **503 Service Unavailable** si algún chequeo falla. Cuerpo en ambos casos:
```json
{
  "status": "Healthy",
  "service": "AulaCheck.Api",
  "version": "0.1.0",
  "environment": "Development",
  "timestampUtc": "2026-11-10T23:59:00Z",
  "integrations": {
    "canvas": { "mode": "Simulated", "description": "Simulador de Canvas (no hay integración real)" },
    "zoom":   { "mode": "Simulated", "description": "Simulador de Zoom (no hay integración real)" }
  },
  "checks": [ { "name": "self", "status": "Healthy", "description": "La API responde" } ]
}
```
- `status`: `Healthy` | `Degraded` | `Unhealthy`. **Solo `Healthy` responde 200.** `Degraded` y `Unhealthy` responden 503 (criterio conservador, verificado por QA).
- `integrations.*.mode` vale siempre `Simulated` mientras no exista una integración real.
