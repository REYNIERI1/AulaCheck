// QA - Estados vacios ilustrados (rediseno): sesiones, dashboard y Estudiante sin sesiones.
import 'package:aulacheck/core/config/textos.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';
import 'helpers/backend_fase11.dart';

void main() {
  testWidgets('estados vacios: sesiones, dashboard y Estudiante sin sesiones', (t) async {
    final b = Backend();
    b.fallos['GET /api/sesiones'] = (o) =>
        resp(200, {'items': [], 'total': 0, 'pagina': 1, 'tamano': 20});
    await abrirAsignatura(t, b);
    expect(find.text(Textos.aunNoHaySesiones), findsOneWidget);
    expect(k('vacio_crear_sesion'), findsOneWidget);

    await toc(t, 'tab_dashboard');
    expect(k('ilustracion_estadisticas'), findsOneWidget);
    await toc(t, 'vacio_ver_sesiones');
    expect(k('lista_sesiones'), findsOneWidget);
    expect(k('ilustracion_estadisticas'), findsNothing);
  });

  testWidgets('Estudiante sin sesiones procesadas: sin porcentaje ni "0 %"', (t) async {
    await montar(t, apiFeliz('Estudiante', {
      '/api/estudiantes/me/resumen-asistencia': (o) => resp(200, [
            {'asignatura': {'id': 31, 'codigo': 'IA1', 'nombre': 'IA'},
             'sesiones': 0, 'presentes': 0, 'tardes': 0, 'ausentes': 0,
             'justificados': 0, 'porcentajeAsistencia': 0,
             'porcentajeAsistenciaConJustificados': 0, 'enRiesgo': false},
          ]),
    }), almacen: almacenConSesion('Estudiante'));
    expect(k('sin_sesiones_31'), findsOneWidget);
    expect(find.textContaining('%'), findsNothing);
  });
}
