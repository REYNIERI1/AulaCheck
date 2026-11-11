# Abstracciones de integración

Aquí vivirán las interfaces con las que la aplicación consume las fuentes de datos externas:

- `ICanvasProvider`: cursos, estudiantes e inscripciones (hoy solo existe un **simulador** de Canvas).
- `IMeetingEventSource`: eventos de reuniones, como entradas y salidas de participantes (hoy solo existe un **simulador** de Zoom).

Todavía no están implementadas (fases futuras). Las implementaciones vivirán en `AulaCheck.Integrations`;
el motor de asistencia y los casos de uso dependerán solo de estas interfaces, nunca de un simulador concreto.
No existe ninguna integración real con Canvas ni con Zoom.
