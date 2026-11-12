# Escenario: referencia-inexistente

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/referencia-inexistente` y sincronizar el periodo `2026-III`.

**Cambio:** la inscripción `SIM-CANVAS-ENR-4036` apunta a `user_id` = `SIM-CANVAS-USER-3999`, que no está en `users.json`. Los totales coinciden.

**Resultado esperado (regla 6):** `Fallida` porque una inscripción apunta a un estudiante inexistente en la instantánea, y **ningún cambio**.
