# Fase 11 – Flutter docente: asignaturas, sesiones, simulador y dashboard (especificación)

Propiedad del arquitecto. Implementa `flutter-dev` en `mobile/`; prueba `qa-tester` en `mobile/test/`.
**Plan:** "Flutter docente: asignaturas, sesiones, simulador, dashboard", verificado con "prueba manual guiada".
**Fuentes:** `docs/contrato-api.md` (fases 4, 6, 7, 8 y 9, con sus precisiones). El contrato no se cambia. El backend no se toca en esta fase.

## Alcance
Las pantallas son para el **Docente** (sus asignaturas). El **Administrador** reutiliza las mismas pantallas sobre todas las asignaturas (`GET /api/asignaturas`), porque la API lo permite y hace falta para confirmar sesiones cortas. El Estudiante no cambia (Fase 12).

## Navegación
Pestaña "Asignaturas" (Docente y Administrador) → **Detalle de asignatura** con 3 pestañas:
1. **Sesiones**
2. **Dashboard**
3. **Parámetros**

Desde una sesión → **Detalle de sesión** con secciones: Datos · Reunión y simulador · Participaciones · Asistencia.

Rutas go_router anidadas bajo el inicio de cada rol (por ejemplo `/docente/asignaturas/:id`, `/docente/sesiones/:id`), conservando la redirección por rol de la Fase 10.

## 1. Sesiones de una asignatura
- Lista paginada (`GET /api/sesiones?asignaturaId=`), con *pull-to-refresh* y carga de más páginas. Filtro por estado (chips). Orden por inicio.
- Cada fila: título, fecha y hora local, duración, chip de estado (Programada, EnCurso, Finalizada, Procesada, Cancelada; color + ícono).
- **Crear sesión** (FAB): título, fecha, hora de inicio, duración en minutos (15–480), tolerancia y % mínimo opcionales (vacío = predeterminados de la asignatura). Envía instantes UTC con `Z`.
- **Crear recurrentes:** título, fecha inicial y final, días de la semana (chips Lunes…Domingo), hora de inicio (`HH:mm`), duración. Nota visible: "La hora es la de Honduras (America/Tegucigalpa)". Muestra cuántas sesiones se crearon.
- Errores del contrato con mensajes claros: `CONFLICTO_HORARIO` (muestra el `detail`), `INICIO_EN_PASADO`, `ASIGNATURA_INACTIVA`, `LIMITE_RECURRENCIA`, 400 por campo.

## 2. Detalle de sesión
- **Datos:** título, horario programado y real, estado, tolerancia, % mínimo, si los parámetros son personalizados.
- **Acciones según el estado** (botones con confirmación):
  - Programada: Editar · Iniciar · Cancelar (motivo opcional).
  - EnCurso: Finalizar.
  - Finalizada: Vista previa de asistencia · Procesar.
  - Procesada: Ver asistencia · Recalcular.
- Errores: `TRANSICION_NO_PERMITIDA` (refresca y muestra el estado actual), `FUERA_DE_VENTANA`, `DOCENTE_CON_SESION_EN_CURSO`, `SESION_NO_EDITABLE`, `OPERACION_CONCURRENTE` ("Inténtelo de nuevo").
- **Auditoría** de la sesión (lista simple: acción, usuario, fecha).

## 3. Reunión y simulador de Zoom (siempre con el distintivo "Datos simulados")
- Sin reunión: botón "Crear reunión simulada" (`POST /api/sesiones/{id}/reunion`).
- Con reunión: muestra proveedor e Id. Si la sesión está EnCurso o Finalizada:
  - **Ejecutar escenario:** lista de `GET /api/simulador/zoom/escenarios` (nombre y descripción) → `POST …/escenarios/{nombre}` (modo `Escalado`). Muestra el resultado: recibidos, nuevos, duplicados, rechazados, anomalías y participaciones.
  - **Generar aleatorio:** semilla, participantes, % no identificados, reconexiones.
- **Participaciones:** por estudiante, intervalos (hora local), reconexiones y minutos.
- **No identificados:** lista con "Vincular" → selector de estudiante matriculado (`GET /api/asignaturas/{id}/matriculas?estado=Activa`) → `POST …/vincular`. Errores `PARTICIPANTE_YA_IDENTIFICADO`, `ESTUDIANTE_NO_MATRICULADO`.
- **Línea de tiempo:** eventos cronológicos con tipo, resultado y anomalía.

## 4. Asistencia
- **Vista previa** (Finalizada): resumen + filas; advertencia si el margen de 15 min no pasó.
- **Procesar:** maneja `MARGEN_EVENTOS_PENDIENTE` (muestra desde cuándo, con `disponibleDesdeUtc` en hora local), `SESION_CORTA_REQUIERE_ADMINISTRADOR` (mensaje al docente) y `SESION_CORTA_REQUIERE_CONFIRMACION` (al Administrador le pide confirmación y reenvía con `confirmarSesionCorta: true`).
- **Lista** (Procesada): por estudiante, estado (color + ícono), % de conexión, minutos, reconexiones, marca "Ajuste manual" y la **explicación**.
- **Ajuste manual:** selector de estado + motivo obligatorio (1–500). `ESTADO_SIN_CAMBIO`. Historial de ajustes del estudiante.
- **Recalcular:** muestra el resumen de cambios.
- **Resumen:** totales por estado y % de asistencia.

## 5. Dashboard de la asignatura (fl_chart)
Datos de `GET /api/asignaturas/{id}/reportes/asistencia`:
- Tarjetas: sesiones procesadas, % de asistencia general, estudiantes en riesgo.
- **Barras:** % de asistencia por sesión (eje X: fecha corta).
- **Dona:** distribución Presente / Tarde / Ausente / Justificado (con leyenda textual; no solo color).
- **Lista "En riesgo":** estudiantes con `enRiesgo`, con su %.
- Estado vacío claro si no hay sesiones procesadas. Los gráficos llevan `Semantics` con el resumen en texto.
- La exportación CSV es de la Fase 12.

## 6. Parámetros de asistencia
- Muestra los predeterminados (`GET …/parametros-asistencia`). El Administrador puede editarlos (`PUT`); el Docente solo los ve.

## Reglas transversales
- Reutilizar lo de la Fase 10: Dio con interceptor, 401 global, `ErrorApp`, estados cargando/vacío/error, `IconoTexto`, colores de estado, tema, textos centralizados, hora local con `intl`.
- Mapear `codigo` de ProblemDetails a mensajes en español; si no hay mapeo, mostrar el `detail` del servidor.
- Tras cada acción, invalidar o refrescar los providers afectados.
- Sin datos inventados: todo sale de la API.
- Formularios con validación local, botones deshabilitados mientras envían, sin doble envío.
- Accesibilidad: como en la Fase 10 (escala 2,0 sin desbordes en 320×640, `Semantics`, 48 dp).
- `Key`s estables documentadas en `mobile/README.md`.
- Dependencia nueva: `fl_chart`.

## Pruebas (qa-tester)
Pruebas de widgets con adaptador Dio falso: listas y filtros; formularios (validación, envío, errores por código); acciones por estado; simulador (escenario, aleatorio, vincular); asistencia (vista previa, procesar con sus 3 errores, ajuste, recalcular); dashboard (con datos y vacío); parámetros por rol; permisos de navegación (Estudiante no accede); escala de texto y tema oscuro. `flutter analyze` sin avisos.

## Prueba guiada (coordinador, emulador exclusivo + API real)
Crear sesión → reunión → iniciar → escenario → vincular → finalizar → vista previa → procesar (tras el margen) → ajuste → dashboard. Los datos creados se limpian al final.

## Fuera de alcance
Reportes e historial con CSV y perfil del estudiante (Fase 12). Gestión administrativa de usuarios, estudiantes y matrículas (P-17).
