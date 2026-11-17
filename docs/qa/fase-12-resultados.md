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

## Rediseño visual
- `flutter test`: **321 / 321 aprobadas**; `flutter analyze`: 0 avisos. Sin defectos de la app; la lógica, las rutas, los providers y las `Key`s no cambiaron.
- Ajustes en `test/inicios_test.dart`, sin quitar verificaciones:
  - Docente: `tarjeta_mis_asignaturas` es ahora un `Text` ("2 asignaturas · 42 estudiantes"). La prueba comprueba ese texto, que tocarlo no navega y que `nav_seccion` abre Asignaturas.
  - Estudiante: el porcentaje se muestra como "72,5 %" / "100 %" y la línea "Sesiones: N · A de N asistidas" (con 6 presentes + 1 tarde = 7 de 10). Se verifican el porcentaje y esa línea, además de los conteos y "En riesgo".
  - Estudiante con 0 sesiones: sigue sin porcentaje ni conteos y con `sin_sesiones_<id>`; la tarjeta con sesiones usa los textos nuevos.
- Sin cambios necesarios en las demás pruebas (el botón del login usa la constante de texto).
- Último ajuste visual (`TarjetaHero`, estados vacíos ilustrados): `flutter test` **323 / 323** y `flutter analyze` sin avisos; sin defectos de la app.
- `inicios_test.dart`, Docente: `tarjeta_mis_asignaturas` es la tarjeta héroe (cifra, "asignaturas · 42 estudiantes" y `inicio_crear_sesion`); no navega y se entra con `nav_seccion`.
- Nueva `test/vacios_ilustrados_test.dart` (2 pruebas): sesiones vacías con `vacio_crear_sesion`; dashboard vacío con `ilustracion_estadisticas` y `vacio_ver_sesiones` que abre Sesiones; Estudiante con `sin_sesiones_<id>` sin "%".
