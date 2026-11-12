# docs/integracion – Guías de integración de clientes

Esta carpeta reúne guías para los **clientes que consumen la API de AulaCheck** (`http://localhost:5250`; desde el emulador Android, `http://10.0.2.2:5250`).

> **Importante:** los clientes (como la app Flutter) hablan **solo** con la API de AulaCheck. **Canvas y Zoom son simuladores** (`CanvasSimulator` / `ZoomSimulator`): **no existe ninguna integración real** con esos servicios, y ningún cliente debe conectarse a ellos ni presentarlos como reales. La app muestra el distintivo "Datos simulados" cuando corresponda.

La fuente de verdad es [`docs/contrato-api.md`](../contrato-api.md), propiedad del arquitecto. Si una guía contradice el contrato, prevalece el contrato. Reporte la diferencia al coordinador.

| Documento | Contenido | Fase |
|---|---|---|
| [flutter-autenticacion.md](flutter-autenticacion.md) | Ciclo de vida completo de la sesión: login con JWT, almacenamiento seguro del token, interceptor Dio, expiración, cierre de sesión (`logout` y `logout-all`), revocación y usuario desactivado (401 antes de expirar), concurrencia en el cliente, navegación por rol con go_router, tratamiento de 401/403/429/5xx por endpoint y checklist de pruebas | 3 y 4A (contrato) → 10 (implementación Flutter) |

Recordatorio de aislamiento: hasta que el usuario autorice un AVD exclusivo de AulaCheck, no se ejecutan `flutter run`, `flutter install` ni `adb install` (ver `CLAUDE.md`, sección 1).
