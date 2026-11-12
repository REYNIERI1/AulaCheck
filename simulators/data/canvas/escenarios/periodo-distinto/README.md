# Escenario: periodo-distinto

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/periodo-distinto` y sincronizar el periodo `2026-III`.

**Cambio:** el archivo está en la carpeta `2026-III`, pero `manifest.periodo` = `"2026-II"`. El proveedor toma el periodo del manifest, no de la carpeta.

**Resultado esperado (regla 6):** `Fallida` porque el periodo de la instantánea no coincide con el solicitado, y **ningún cambio**.
