# AulaCheck.Integrations

Implementaciones de las fuentes de datos externas de AulaCheck.

**Hoy solo hay simuladores.** No existe ninguna integración real con Canvas ni con Zoom.
Los datos simulados se marcan con `Fuente = "CanvasSimulator"` / `"ZoomSimulator"`.

- Configuración: sección `Integrations` (`CanvasMode`, `ZoomMode`); por ahora el único valor válido es `Simulated`.
- Las implementaciones de `ICanvasProvider` e `IMeetingEventSource` (definidas en `AulaCheck.Application`) llegarán en fases futuras.
