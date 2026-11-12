# Escenario: json-invalido

Datos ficticios y simulados (CanvasSimulator). Copia del periodo por defecto `2026-III` con un único cambio. Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/json-invalido` y sincronizar el periodo `2026-III`.

**Cambio:** `enrollments.json` está truncado: a la última inscripción le falta la llave de cierre y falta el corchete final. **Este archivo NO es JSON válido a propósito.**

**Resultado esperado:** `SimulatedCanvasProvider` lanza `ProveedorExternoException` con un mensaje genérico (sin rutas absolutas ni datos personales). La sincronización queda `Fallida`, con **ningún cambio**.
