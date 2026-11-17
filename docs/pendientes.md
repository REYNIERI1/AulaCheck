# Registro de pendientes (revisión integral en la Fase 13)

Lo mantiene el arquitecto. Reúne decisiones abiertas, limitaciones conocidas y mejoras **no bloqueantes**. Ninguna impidió cerrar su fase.

| Id | Origen | Pendiente | Tipo | Estado |
|---|---|---|---|---|
| P-01 | Fase 4 (ADR 0003) | Mitigación de la enumeración de cuentas en el login | Seguridad, decisión del usuario | Abierto |
| P-02 | Fase 4 | Refresh token (hoy el token dura 60 min y luego hay que volver a iniciar sesión) | Funcionalidad | Abierto |
| P-03 | Fases 4–5 | Cuentas de usuario para los estudiantes creados por CRUD o importados de Canvas (hoy no tienen usuario) | Funcionalidad, decisión del usuario | Abierto |
| P-04 | Fase 5 (O5-3) | Un vínculo externo huérfano (solo posible con un borrado por SQL) deja la entidad omitida. Hay recuperación manual documentada en `docs/integracion/canvas-vinculos-huerfanos.md` | Operación | Mitigado |
| P-05 | Fase 5 (O5-4) | El texto "Interrumpida" de las ejecuciones concurrentes de la bitácora puede confundir | Usabilidad | Abierto |
| P-06 | Fases 4–7 | Con menos de ~1 GB de memoria libre, SQL Server pagina y la suite de integración sufre tiempos de espera | Entorno | Abierto |
| P-07 | Fase 6 (O6-5) | Reasignar el docente de una asignatura no reubica sus sesiones; los conflictos usan el docente actual | Limitación conocida | Abierto |
| P-08 | Fase 6 | Edición o cancelación en bloque de una serie recurrente; feriados | Funcionalidad | Abierto |
| P-09 | Fase 6 (O6-1) | Pérdida del acuse del COMMIT: responde 409 en vez de confirmar el éxito (no se implementó `verifySucceeded`) | Robustez | Aceptado |
| P-10 | Fase 7 | Deshacer una vinculación manual de participante | Funcionalidad | Abierto |
| P-11 | Fase 7 → 8 | Eventos que llegan con la asistencia ya procesada: se rechazarán (`ASISTENCIA_PROCESADA`) y necesitarán un reproceso explícito | Diseño, implementación en la Fase 8 | Abierto |
| P-13 | Fase 8 | Revertir un ajuste manual de asistencia al cálculo automático | Funcionalidad | Abierto |
| P-14 | Fase 8 | Vincular participantes no identificados con la sesión ya `Procesada` (hoy hay que hacerlo antes de procesar) | Funcionalidad | Abierto |
| P-15 | Fase 9 | Reportes consolidados de varias asignaturas o por periodo para el Administrador; exportación a PDF | Funcionalidad | Abierto |
| P-16 | Fase 9 | Confirmar las decisiones de la Fase 9 tomadas en ausencia del usuario (`docs/revision-usuario.md`) | Decisión del usuario | Abierto |
| P-17 | Fase 10 | Gestión administrativa completa en la app (usuarios, asignaturas, estudiantes, matrículas, sincronización); hoy solo navegación y conteos | Funcionalidad, evaluar en la Fase 13 | Abierto |
| P-18 | Fase 10 | Paquetes agregados al Android SDK: imagen `android-36;google_apis;x86_64` (instalada a propósito, ~4,3 GB) y, por Gradle, Platform 35 y CMake 3.22.1. Decidir si se conservan al terminar el proyecto | Entorno, decisión del usuario | Abierto |
| P-19 | Fase 10 | Pruebas `integration_test` automatizadas en el emulador exclusivo, en lugar de `adb input` | Calidad | Resuelto en la Fase 11 |
| P-20 | Fase 11 | Probar en el emulador el procesamiento de una sesión de duración normal (solo se probó una sesión corta) | Calidad | Abierto |
| P-21 | Fase 11 | La prueba guiada escribe en AulaCheckDB y depende de su limpieza; evaluar una base de pruebas separada | Calidad | Abierto |
| P-22 | Fase 12 | Prueba en el emulador con la API real de la Fase 12 (estudiante con registros procesados, exportación de CSV real); se cubrirá en la validación visual del rediseño | Calidad | Abierto |
| P-23 | Rediseño | Elementos del boceto sin soporte en la API: nombre del profesor en "Mis clases", "% de asistencia" global del Administrador, notificaciones, recuperación de contraseña real, pantallas "Usuarios" y "Ajustes" y pestañas globales del Docente (ver P-17) | Funcionalidad, evaluar en la Fase 13 | Abierto |
| P-24 | Rediseño | Las cifras de las tarjetas del dashboard de la asignatura siguen en color oscuro; pasarlas a azul como el resto de las métricas | Visual, menor | Abierto |
| P-12 | Fase 7 | Webhook real de Zoom (firma, verificación de URL); hoy la ingesta genérica es solo para el Administrador con JWT | Integración futura | Abierto |
