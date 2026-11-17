# AulaCheck – Sistema Inteligente de Asistencia Académica

Proyecto de la clase **Programación Móvil I**, Universidad Tecnológica de Honduras (UTH).

AulaCheck automatiza el registro de asistencia en clases virtuales. Calcula la asistencia a partir de los eventos de conexión de los participantes (entrada, salida y reconexión), aplicando un porcentaje mínimo de conexión y una tolerancia de tardanza.

> **Importante:** las fuentes de datos de **Canvas y Zoom son simuladas**. El sistema está diseñado con interfaces (`ICanvasProvider`, `IMeetingEventSource`) para poder sustituir los simuladores por integraciones reales en el futuro, pero **actualmente no existe ninguna integración real** con Canvas ni con Zoom.

## Tecnologías
- Flutter / Dart (Android)
- ASP.NET Core Web API (.NET 10, C#)
- SQL Server (base de datos `AulaCheckDB`)
- REST + JWT
- Git

## Estructura
```
backend/     API ASP.NET Core (Clean Architecture simplificada) y pruebas
database/    scripts de seed, vistas y verificación
simulators/  datos de los simuladores de Canvas y Zoom
mobile/      app Flutter
docs/        arquitectura, plan, contrato de API, QA
scripts/     utilidades de desarrollo
```

## Entorno de desarrollo
El SDK de .NET 10 se instala **dentro del proyecto** (`.dotnet/`, no versionado) para no afectar otras instalaciones:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\setup-dotnet.ps1   # instala el SDK local
powershell -NoProfile -File scripts\dotnet.ps1 --info                         # usa el SDK local
```

Plan de desarrollo: [docs/plan-desarrollo.md](docs/plan-desarrollo.md)

## Estado del proyecto
Fases 0 a 13 completadas (tags `fase-0` … `fase-13`, más `rediseno-v1` y `rediseno-v2` del rediseño visual). Pruebas: **2060** de backend (unitarias, de base de datos y de integración) y **323** de Flutter, más pruebas de punta a punta en el emulador contra la API real.

- **Demostración:** [docs/guion-demo.md](docs/guion-demo.md) (pasos exactos; `scripts\demo-iniciar.ps1`, `scripts\preparar-demo.ps1`, `scripts\limpiar-demo.ps1` y `scripts\demo-detener.ps1`).
- **Informes por fase:** [docs/fases/](docs/fases/) · **QA:** [docs/qa/](docs/qa/) · **Contrato de la API:** [docs/contrato-api.md](docs/contrato-api.md) · **Modelo de datos:** [docs/modelo-datos.md](docs/modelo-datos.md).
- **Pendientes y limitaciones conocidas:** [docs/pendientes.md](docs/pendientes.md).
- **App Flutter:** [mobile/README.md](mobile/README.md). **Emulador exclusivo del proyecto:** `scripts\emulador.ps1`.
