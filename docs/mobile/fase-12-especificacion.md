# Fase 12 – Flutter: reportes y perfil del estudiante (especificación)

Propiedad del arquitecto. Implementa `flutter-dev` en `mobile/`; prueba `qa-tester`.
**Plan:** "Flutter: reportes y perfil del estudiante", verificado con "pruebas de widgets y prueba manual".
**Fuentes:** `docs/contrato-api.md` (fases 8 y 9, con sus precisiones). El contrato y el backend no cambian.

## 1. Estudiante
### Mi asistencia (detalle)
- Desde cada tarjeta de asignatura del inicio (`resumen_<id>`) se abre el **detalle de la asignatura**:
  - encabezado con los indicadores de `GET /api/estudiantes/me/resumen-asistencia` (%, conteos, "En riesgo");
  - lista paginada de sus registros (`GET /api/estudiantes/me/asistencias?asignaturaId=`): título de la sesión, fecha local, estado (color + ícono), % de conexión, minutos, marca "Ajuste manual" y la **explicación**;
  - estado vacío: "Aún no hay sesiones procesadas".
- Pestaña nueva **"Asistencia"** en la barra del Estudiante (Inicio · Asistencia · Asignaturas · Perfil): todos sus registros, con filtro por asignatura. Las pruebas de QA de la Fase 10 que fijan 3 destinos para el Estudiante se actualizarán.

### Perfil del estudiante
- Además de lo de la Fase 10: número de cuenta, asignaturas matriculadas (`GET /api/estudiantes/me/matriculas`) y un resumen global calculado en el cliente a partir del resumen por asignatura (total de sesiones, % global = suma de presentes + tardes / suma de sesiones; "—" si no hay sesiones).

## 2. Docente y Administrador: reportes
En el detalle de asignatura se agrega la pestaña **"Reportes"** (Sesiones · Dashboard · Reportes · Parámetros):
- **Filtro de rango** (desde / hasta, opcional; máximo 366 días; se envía en UTC con `Z`). Error 400 del servidor mostrado con claridad.
- **Tabla por estudiante** (`GET /api/asignaturas/{id}/reportes/asistencia`): cuenta, nombre, sesiones, P/T/A/J, % de asistencia, % con justificados, promedio de conexión, "En riesgo", "Matrícula retirada" si `matriculaActiva = false`. Adaptable: tarjetas en pantallas estrechas. Orden por cuenta; opción "Solo en riesgo".
- **Totales** del reporte.
- Al tocar un estudiante → **Historial del estudiante** (`GET /api/estudiantes/{id}/historial-asistencia?asignaturaId=`): indicadores y registros con explicación. 404 → "Sin registros en sus asignaturas".
- **Exportar CSV** (los tres del contrato): reporte de la asignatura, historial del estudiante y asistencia de una sesión (botón nuevo en la pantalla de asistencia de la Fase 11, solo si la sesión está `Procesada`).
  - Se descarga con Dio como bytes (`ResponseType.bytes`), se guarda en el directorio temporal de la app con el nombre de `Content-Disposition` y se abre la hoja de **compartir** del sistema.
  - Dependencias nuevas: `path_provider` y `share_plus`. La descarga y el guardado van detrás de una interfaz inyectable (`ExportadorCsv`) para que QA la sustituya.
  - Errores: `LIMITE_EXPORTACION` ("Acote el rango de fechas"), `SESION_NO_PROCESADA`, red.
  - El CSV no se muestra ni se registra en logs.

## Reglas transversales
- Reutilizar la base de las fases 10 y 11: errores por `codigo`, estados, colores, `IconoTexto`, hora local, textos centralizados, accesibilidad (escala 2,0 en 320×640, tema oscuro, `Semantics`).
- Sin datos inventados.
- `Key`s estables documentadas en `mobile/README.md`.
- Rutas nuevas bajo el inicio de cada rol; el Estudiante nunca accede a las rutas de reportes de gestión, ni el Docente a las del Estudiante.

## Pruebas (qa-tester)
- **Widgets:** detalle y lista del estudiante (paginación, filtro, vacío, explicación); perfil ampliado y % global; tabla de reportes (filtro de rango, solo en riesgo, retirados, vacío); historial (200 y 404); exportación con `ExportadorCsv` falso (éxito, `LIMITE_EXPORTACION`, red); navegación por rol; escala 2,0 y tema oscuro. Regresión de las pruebas anteriores. `flutter analyze` sin avisos.
- **Prueba en el emulador con la API real** (`integration_test`): con una sesión procesada de prueba, el Estudiante ve su registro y su explicación; el Docente ve el reporte y exporta el CSV (se verifica que el archivo existe y empieza con el BOM y los encabezados). Limpieza total al final.

## Fuera de alcance
PDF, reportes consolidados (P-15), gestión administrativa (P-17).
