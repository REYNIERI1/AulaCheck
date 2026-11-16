# QA Fase 12 – Flutter: reportes y perfil del estudiante

Fecha: 2026-11-16 · `flutter test` sin dispositivo (no se usó el emulador).

## Resultado
- `flutter test`: **321 / 321 aprobadas**. Son las 315 anteriores más las 6 de `test/fase12_flujo_test.dart`.
- `flutter analyze`: 0 avisos.
- Defectos de producción: ninguno.

## Cambios en las pruebas
- `test/navegacion_test.dart`, "barra inferior por rol": el Estudiante ahora tiene 4 destinos (Inicio · Asistencia · Asignaturas · Perfil). La prueba verifica que `nav_asistencia` abre `mi_asistencia` (índice 1) y que `nav_seccion` sigue abriendo Asignaturas (índice 2). Docente y Administrador siguen con 3 destinos y sin `nav_asistencia`. El cambio venía de la Fase 12 y es legítimo, no un defecto.
- `test/fase12_flujo_test.dart`: versiona la prueba temporal de flutter-dev (`.tools/fase12_flujo_test.dart`) usando los helpers de QA. Cubre 6 casos:
  - Estudiante y Docente en escala 1,0 y en escala 2,0 con tema oscuro;
  - exportación con `ExportadorCsv` y `salidaArchivosProvider` falsos;
  - historial con 200 y con 404;
  - filtro por rango y "solo en riesgo";
  - matrícula retirada;
  - tabla en pantalla ancha.

Registro de la ejecución: `.tools/qa-f12-final.txt`.
