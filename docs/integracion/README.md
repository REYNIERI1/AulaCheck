# docs/integracion – Guías de integración de clientes

Esta carpeta reúne guías para los **clientes que consumen la API de AulaCheck** (`http://localhost:5250`; desde el emulador Android, `http://10.0.2.2:5250`).

> **Importante:** los clientes (como la app Flutter) hablan **solo** con la API de AulaCheck. **Canvas y Zoom son simuladores** (`CanvasSimulator` / `ZoomSimulator`): **no existe ninguna integración real** con esos servicios, y ningún cliente debe conectarse a ellos ni presentarlos como reales. La app muestra el distintivo "Datos simulados" cuando corresponda.

## Estado de las fuentes simuladas
| Fuente | Estado | Detalle |
|---|---|---|
| Canvas | **Simulador implementado** (Fase 5): `SimulatedCanvasProvider`, `Proveedor = "CanvasSimulator"` | Lee archivos JSON **ficticios** de `simulators/data/canvas/` (ver su `README.md`). La sincronización la ejecuta solo el Administrador, con `POST /api/integraciones/canvas/sincronizaciones` (ver el contrato, sección "Fase 5"). **No hay conexión real con Canvas.** |
| Zoom | **Simulador implementado** (Fase 7): `SimulatedZoomProvider`, `Proveedor = "ZoomSimulator"` | Escenarios JSON **ficticios** de `simulators/data/zoom/escenarios/` y un generador aleatorio reproducible (ver [zoom-simulador.md](zoom-simulador.md)). Los eventos llegan a la API por los endpoints del contrato, sección "Fase 7". **No hay conexión real con Zoom.** |

Para un cliente (Flutter), los estudiantes y matrículas que crea la sincronización son datos académicos normales de AulaCheck. Si se muestra su origen, debe indicarse como "Datos simulados" (`CanvasSimulator`), nunca como "Canvas".

La fuente de verdad es [`docs/contrato-api.md`](../contrato-api.md), propiedad del arquitecto. Si una guía contradice el contrato, prevalece el contrato. Reporte la diferencia al coordinador.

| Documento | Contenido | Fase |
|---|---|---|
| [flutter-autenticacion.md](flutter-autenticacion.md) | Ciclo de vida completo de la sesión: login con JWT, almacenamiento seguro del token, interceptor Dio, expiración, cierre de sesión (`logout` y `logout-all`), revocación y usuario desactivado (401 antes de expirar), concurrencia en el cliente, navegación por rol con go_router, tratamiento de 401/403/429/5xx por endpoint y checklist de pruebas | 3 y 4A (contrato) → 10 (implementación Flutter) |
| [canvas-vinculos-huerfanos.md](canvas-vinculos-huerfanos.md) | **Para el operador, no para clientes.** Diagnóstico de `VINCULO_INVALIDO` (vínculo externo de `CanvasSimulator` cuyo estudiante o asignatura ya no existe) y procedimiento manual de recuperación: solo sobre `AulaCheckDB`, un SELECT previo y el borrado en una transacción de un único vínculo. No se ejecuta automáticamente. | 5 |
| [zoom-simulador.md](zoom-simulador.md) | Cómo funciona el simulador de Zoom: formato de los escenarios, modos de tiempo (`Escalado`/`Real`), marcadores `{matriculado:N}`, generador aleatorio, códigos de error y cómo se reemplazaría por una integración real futura (`ZoomWebhookAdapter`, que **no existe**). Incluye notas para la app Flutter. | 7 |

Recordatorio de aislamiento: hasta que el usuario autorice un AVD exclusivo de AulaCheck, no se ejecutan `flutter run`, `flutter install` ni `adb install` (ver `CLAUDE.md`, sección 1).
