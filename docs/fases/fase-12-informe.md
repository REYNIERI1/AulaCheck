# Fase 12 – Flutter: reportes y perfil del estudiante (informe técnico)

**Fecha:** 16-nov-2026 · **Estado:** completada · **Especificación:** [fase-12-especificacion.md](../mobile/fase-12-especificacion.md) · **QA:** [fase-12-resultados](../qa/fase-12-resultados.md)

## Funcionalidades
- **Estudiante:**
  - detalle de asistencia por asignatura: indicadores y registros paginados con explicación;
  - pestaña nueva "Asistencia" (Inicio · Asistencia · Asignaturas · Perfil) con filtro por asignatura;
  - perfil ampliado con matrículas y % global calculado a partir de los datos reales.
- **Docente y Administrador:**
  - pestaña "Reportes" en el detalle de la asignatura: filtro de rango (máximo 366 días, en UTC), tabla en pantalla ancha o tarjetas en pantalla estrecha, "Solo en riesgo", matrícula retirada y totales;
  - historial del estudiante (con su 404 "Sin registros en sus asignaturas");
  - exportación de los 3 CSV (asignatura, historial y sesión), que se guardan en el directorio temporal de la app y se comparten con la hoja del sistema.
- **Dependencias nuevas:** `path_provider` y `share_plus`, para la exportación.

## Pruebas
- **Flutter:** **321/321** (315 anteriores + 6 nuevas de la Fase 12) y `flutter analyze` sin avisos.
- Se actualizó la prueba de navegación por el cambio legítimo de la barra del estudiante (4 destinos).
- **Backend:** no cambió; su última regresión es la de la Fase 10 (2060/2060).
- **Defectos:** ninguno.
- **No incluido, por decisión de economía del usuario:** la prueba en el emulador con la API real que preveía la especificación (P-22).

## Integridad
- AulaCheckDB sin cambios: la huella es idéntica a la del inicio de la Fase 11.
- API y emulador detenidos.

## Pendientes
- **P-22:** prueba de la Fase 12 en el emulador con la API real (estudiante con registros procesados y exportación de CSV real). Se cubrirá en la validación visual del rediseño.
