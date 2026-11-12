# Escenario: sin-cursos

Datos ficticios y simulados (CanvasSimulator). Uso: `Integrations:Canvas:RutaDatos` = `simulators/data/canvas/escenarios/sin-cursos` y sincronizar el periodo `2026-III`.

**Cambio:** `courses.json`, `users.json` y `enrollments.json` son arreglos vacíos, y los totales declarados son 0/0/0 (coherentes). El manifest está `completo: true`.

**Resultado esperado (regla 6):** `Fallida` porque no hay cursos, y **ningún cambio**. En particular, no se retira ninguna matrícula, aunque la instantánea esté "vacía".
