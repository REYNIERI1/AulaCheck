# Escenario: incompleto

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/incompleto` y sincronizar el periodo `2026-III`.

**Cambio:** `manifest.json` declara `"completo": false`. Los totales sí coinciden (5/15/36).

**Resultado esperado (contrato, regla 6):** se aborta toda la sincronización. Resultado `Fallida`, con un error que indica instantánea incompleta y **ningún cambio** en asignaturas, estudiantes, matrículas ni vínculos.
