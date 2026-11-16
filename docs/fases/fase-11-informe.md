# Fase 11 – Flutter docente: asignaturas, sesiones, simulador y dashboard (informe técnico)

**Fecha:** 15-nov-2026 · **Estado:** completada · **Especificación:** [fase-11-especificacion.md](../mobile/fase-11-especificacion.md) · **QA:** [fase-11-resultados](../qa/fase-11-resultados.md)

## Funcionalidades (Docente; el Administrador usa las mismas pantallas sobre todas las asignaturas)
- **Detalle de asignatura** con pestañas Sesiones · Dashboard · Parámetros.
- **Sesiones:** lista paginada con filtro por estado; crear sesión; crear serie recurrente (hora de Honduras); editar, iniciar, finalizar y cancelar según el estado; auditoría.
- **Simulador de Zoom** (con el distintivo "Datos simulados"): reunión simulada, escenarios, generador aleatorio, resultado de la ingesta, participaciones, vinculación de no identificados y línea de tiempo.
- **Asistencia:** vista previa con advertencia de margen, procesar (incluida la confirmación de sesión corta del Administrador), lista con explicación, ajuste manual con motivo, historial y recálculo.
- **Dashboard** (fl_chart): sesiones procesadas, % de asistencia, barras por sesión, dona por estado y estudiantes en riesgo.
- **Parámetros de asistencia:** el Docente los ve; el Administrador los edita.
- Errores de la API mapeados por `codigo` a mensajes en español (con `estadoActual` y `disponibleDesdeUtc`).

## Decisiones
- El Administrador entra a las asignaturas desde la tarjeta de su inicio (sin cuarta pestaña).
- El usuario levantó el 15-nov las restricciones sobre aplicaciones abiertas (CLAUDE.md actualizado); QA usó el emulador exclusivo y la API con los scripts del proyecto.
- El usuario pidió no extender la QA; la fase se cerró con lo ya ejecutado. El backend no cambió, así que no se repitió su regresión (2060/2060 en la Fase 10).

## Pruebas
- **Flutter:** 315/315 (227 anteriores + 88 nuevas); `flutter analyze` sin avisos.
- **Prueba guiada automatizada** (`integration_test`, emulador exclusivo + API real), ambas partes en verde:
  1. Docente: crear sesión → reunión → iniciar → escenario `no-identificados` (10 eventos, 3 no identificados) → vincular → finalizar → vista previa → mensaje "Disponible desde" al procesar antes del margen.
  2. Administrador, tras el margen: procesar con confirmación de sesión corta → explicación en las 5 filas → ajuste a Justificado → recalcular conserva el ajuste → dashboard.
  - Todo lo mostrado por la app coincide con la base.
- **Defectos:** ninguno.

## Integridad
- AulaCheckDB: limpieza transaccional de lo creado por la prueba; huella idéntica a la del inicio de la fase.
- API y emulador exclusivo detenidos; puerto 5250 libre.

## Pendientes
- P-19 resuelto (pruebas `integration_test` en el emulador).
- **P-20:** en el emulador solo se probó el procesamiento de una sesión corta; falta una sesión de duración normal (O11-1).
- **P-21:** la prueba guiada escribe en AulaCheckDB y depende de su limpieza (`.tools\qa-f11-limpieza.sql`); evaluar una base de pruebas separada (O11-2).
