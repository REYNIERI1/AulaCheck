# Escenario: totales-incorrectos

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/totales-incorrectos` y sincronizar el periodo `2026-III`.

**Cambio:** `manifest.totales.inscripciones` = 37, pero `enrollments.json` tiene 36 elementos. Cursos (5) y estudiantes (15) coinciden.

**Resultado esperado (regla 6):** `Fallida` por totales que no coinciden y **ningún cambio**.
