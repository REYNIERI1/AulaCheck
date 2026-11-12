# Escenario: ids-duplicados

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/ids-duplicados` y sincronizar el periodo `2026-III`.

**Cambio:** la última inscripción (antes `SIM-CANVAS-ENR-4036`) reutiliza el id `SIM-CANVAS-ENR-4035`. Las dos inscripciones con ese id apuntan a cursos y estudiantes válidos. Los totales coinciden (36).

**Resultado esperado (regla 6):** `Fallida` por identificadores externos duplicados, y **ningún cambio**.
