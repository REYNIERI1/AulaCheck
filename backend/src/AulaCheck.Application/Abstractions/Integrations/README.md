# Abstracciones de integración

Interfaces con las que la aplicación consume las fuentes de datos externas:

- `ICanvasProvider` (Fase 5): instantánea de cursos, estudiantes e inscripciones de un periodo, con los tipos
  neutrales `InstantaneaCanvas`, `TotalesDeclarados`, `CursoExterno`, `EstudianteExterno` e `InscripcionExterna`.
  Los errores de lectura o formato se notifican con `ProveedorExternoException`. Hoy la única implementación es un
  **simulador** de Canvas (`SimulatedCanvasProvider`, proyecto `AulaCheck.Integrations`).
- `IMeetingEventSource` (fase futura): eventos de reuniones, como entradas y salidas de participantes (hoy solo
  existirá un **simulador** de Zoom).

El motor de sincronización (`Application/Integraciones`) y el de asistencia dependen solo de estas interfaces,
nunca de un simulador concreto. No existe ninguna integración real con Canvas ni con Zoom.
