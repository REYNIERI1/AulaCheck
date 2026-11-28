// QA Fase 12 - Flujos de reportes y perfil del Estudiante (base: prueba de flutter-dev).
import 'dart:convert';
import 'dart:typed_data';

import 'package:aulacheck/features/reportes/data/exportador_csv.dart';
import 'package:aulacheck/app.dart';
import 'package:aulacheck/core/network/api_cliente.dart';
import 'package:aulacheck/core/storage/almacen_seguro.dart';
import 'package:aulacheck/core/time/reloj.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

class SalidaFalsa implements SalidaArchivos {
  final guardados = <String, Uint8List>{};
  final compartidos = <String>[];
  @override
  Future<String> guardar(String nombre, Uint8List bytes) async {
    guardados[nombre] = bytes;
    return '/tmp/$nombre';
  }

  @override
  Future<void> compartir(String ruta, String nombre) async => compartidos.add(ruta);
}

Map<String, dynamic> registro(int i, {int asig = 21}) => {
  'sesionId': i,
  'asignatura': {'id': asig, 'codigo': asig == 21 ? 'PM1' : 'BD2', 'nombre': 'X'},
  'titulo': 'Sesion numero $i con titulo largo para probar',
  'inicioRealUtc': '2026-11-${(i % 20 + 1).toString().padLeft(2, '0')}T16:00:00Z',
  'estado': i.isEven ? 'Presente' : 'Ausente',
  'porcentajeConexion': 68.5, 'minutosConectado': 61.25, 'esAjusteManual': i == 1,
  'explicacion': {'codigo': 'X', 'texto': 'Conexion del 68,50 % (minimo 75 %) registro $i'},
};

Map<String, dynamic> indicadores(int id, {bool riesgo = false, bool activa = true}) => {
  'estudianteId': id, 'numeroCuenta': '2026100$id', 'nombreCompleto': 'Estudiante Numero $id Con Apellidos Largos',
  'matriculaActiva': activa, 'sesiones': 10, 'presentes': 6, 'tardes': 1, 'ausentes': 2, 'justificados': 1,
  'porcentajeAsistencia': riesgo ? 40.0 : 90.0, 'porcentajeAsistenciaConJustificados': 80.0,
  'promedioConexion': 77.77, 'minutosConectados': 500.0, 'enRiesgo': riesgo,
};

class Api {
  final consultas = <String, Map<String, dynamic>>{};
  bool limite = false;
  ResponseBody manejar(RequestOptions o, String rol) {
    consultas[o.path] = o.queryParameters;
    final p = o.path;
    if (p == '/api/estudiantes/me/asistencias') {
      final asig = o.queryParameters['asignaturaId'];
      final pag = o.queryParameters['pagina'] as int;
      if (asig == 22) return resp(200, {'items': [], 'total': 0, 'pagina': 1, 'tamano': 20});
      return resp(200, {'items': [registro(pag), if (pag == 1 && asig == null) registro(9, asig: 22)], 'total': asig == null ? 3 : 2, 'pagina': pag, 'tamano': 20});
    }
    if (p == '/api/asignaturas' ) {
      return resp(200, {'items': [{'id': 11, 'codigo': 'PM1', 'nombre': 'Programacion Movil I', 'seccion': 'A', 'periodo': '2026-III', 'activa': true, 'estudiantesMatriculados': 3}], 'total': 1, 'pagina': 1, 'tamano': 100});
    }
    if (p == '/api/asignaturas/11') return resp(200, {'id': 11, 'codigo': 'PM1', 'nombre': 'Programacion Movil I', 'seccion': 'A', 'periodo': '2026-III', 'activa': true});
    if (p == '/api/sesiones') return resp(200, {'items': [], 'total': 0, 'pagina': 1, 'tamano': 20});
    if (p == '/api/asignaturas/11/reportes/asistencia') {
      if (o.queryParameters['desde'] == DateTime(2020, 1, 1).toUtc().toIso8601String()) {
        return resp(400, {'title': 'x', 'status': 400, 'errors': {'hasta': ['El rango no puede superar 366 dias.']}});
      }
      return resp(200, {'umbralRiesgo': 80, 'sesiones': [], 'estudiantes': [indicadores(1), indicadores(2, riesgo: true), indicadores(3, activa: false)],
        'totales': {'sesiones': 10, 'registros': 30, 'presentes': 18, 'tardes': 3, 'ausentes': 6, 'justificados': 3, 'porcentajeAsistencia': 70.0, 'estudiantesEnRiesgo': 1}});
    }
    if (p == '/api/estudiantes/2/historial-asistencia') {
      return resp(200, {'estudiante': {'id': 2, 'numeroCuenta': '20261002', 'nombreCompleto': 'Estudiante Numero 2'},
        'porAsignatura': [{'asignatura': {'id': 11, 'codigo': 'PM1', 'nombre': 'X'}, 'indicadores': indicadores(2, riesgo: true)}],
        'registros': [{...registro(4), 'asignaturaId': 11}..remove('asignatura')]});
    }
    if (p == '/api/estudiantes/3/historial-asistencia') return resp(404, {'detail': 'x'});
    if (p.endsWith('.csv')) {
      if (limite) {
        return ResponseBody.fromString(jsonEncode({'detail': 'x', 'codigo': 'LIMITE_EXPORTACION'}), 422,
            headers: {Headers.contentTypeHeader: ['application/problem+json']});
      }
      return ResponseBody.fromBytes([0xEF, 0xBB, 0xBF, ...utf8.encode('"NumeroCuenta","NombreCompleto"\r\n')], 200, headers: {
        Headers.contentTypeHeader: ['text/csv; charset=utf-8'],
        'content-disposition': ['attachment; filename="asistencia-detalle-asignatura-11.csv"'],
      });
    }
    return apiFeliz(rol)(o) as ResponseBody;
  }
}

Future<(Api, SalidaFalsa)> montarF12(WidgetTester t, String rol, {double escala = 1, ThemeMode tema = ThemeMode.light, bool chico = false}) async {
  usarTelefono(t, escala: escala);
  final api = Api();
  final salida = SalidaFalsa();
  await t.pumpWidget(ProviderScope(
    overrides: [
      almacenSeguroProvider.overrideWithValue(almacenConSesion(rol)),
      httpClientAdapterProvider.overrideWithValue(ApiFalsa((o) => api.manejar(o, rol))),
      relojProvider.overrideWithValue(RelojFijo(ahoraFijo)),
      salidaArchivosProvider.overrideWithValue(salida),
    ],
    child: AulaCheckApp(themeMode: tema),
  ));
  if (chico) t.view.physicalSize = const Size(960, 1920);
  await t.pumpAndSettle();
  return (api, salida);
}

Future<void> toc(WidgetTester t, String key) async {
  if (find.byType(SnackBar).evaluate().isNotEmpty) {
    await t.pump(const Duration(seconds: 5));
    await t.pumpAndSettle();
  }
  await tocar(t, key);
}

Future<void> escribir(WidgetTester t, String key, String texto) async {
  await t.ensureVisible(k(key));
  await t.pumpAndSettle();
  await t.enterText(k(key), texto);
  await t.pumpAndSettle();
}

void main() {
  testWidgets('Exportar guarda directo en Descargas y no abre la hoja de compartir', (t) async {
    final api = Api();
    final salida = SalidaDescargasFalsa();
    await montar(
      t,
      (o) => api.manejar(o, 'Docente'),
      almacen: almacenConSesion('Docente'),
      overrides: [salidaArchivosProvider.overrideWithValue(salida)],
    );
    await toc(t, 'nav_seccion');
    await toc(t, 'asignatura_11');
    await toc(t, 'tab_reportes');
    await toc(t, 'reporte_exportar');
    expect(salida.guardados, ['asistencia-detalle-asignatura-11.csv']);
    expect(salida.compartidos, isEmpty);
    expect(find.text('Guardado en Descargas: asistencia-detalle-asignatura-11.csv'), findsOneWidget);
    sinErrores(t);
  });

  for (final cfg in [(1.0, ThemeMode.light, false), (2.0, ThemeMode.dark, true)]) {
    testWidgets('Estudiante x${cfg.$1}', (t) async {
      await montarF12(t, 'Estudiante', escala: cfg.$1, tema: cfg.$2, chico: cfg.$3);
      expect(t.widget<NavigationBar>(k('barra_navegacion')).destinations, hasLength(4));
      sinErrores(t);
      // detalle desde la tarjeta
      await toc(t, 'resumen_21');
      expect(k('detalle_mi_asistencia'), findsOneWidget);
      expect(k('detalle_indicadores'), findsOneWidget);
      expect(k('registro_1'), findsOneWidget);
      expect(k('registro_ajuste_1'), findsOneWidget);
      expect(find.textContaining('registro 1'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'registros_cargar_mas');
      expect(k('registro_2'), findsOneWidget);
      expect(k('registros_cargar_mas'), findsNothing);
      sinErrores(t);
      await toc(t, 'boton_volver');
      await toc(t, 'resumen_22');
      expect(find.descendant(of: k('detalle_mi_asistencia_lista'), matching: k('estado_vacio')), findsOneWidget);
      await toc(t, 'boton_volver');
      // pestaña asistencia
      await toc(t, 'nav_asistencia');
      expect(k('mi_asistencia'), findsOneWidget);
      expect(k('registro_9'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'filtro_asignatura_22');
      expect(find.descendant(of: k('mi_asistencia'), matching: k('estado_vacio')), findsOneWidget);
      await toc(t, 'filtro_asignatura_21');
      expect(k('registro_1'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'nav_seccion');
      expect(k('mis_matriculas_estudiante'), findsOneWidget);
      // perfil
      await toc(t, 'nav_perfil');
      await t.ensureVisible(k('perfil_global_porcentaje'));
      await t.pumpAndSettle();
      // (6+1+4+0)/(10+4) = 78,57
      expect(find.textContaining('78,57 %'), findsOneWidget);
      expect(k('perfil_matricula_21'), findsOneWidget);
      await t.ensureVisible(k('perfil_cerrar_todas'));
      await t.pumpAndSettle();
      sinErrores(t);
    });

    testWidgets('Docente reportes x${cfg.$1}', (t) async {
      final (api, salida) = await montarF12(t, 'Docente', escala: cfg.$1, tema: cfg.$2, chico: cfg.$3);
      await toc(t, 'nav_seccion');
      await toc(t, 'asignatura_11');
      await toc(t, 'tab_reportes');
      expect(k('reporte_totales'), findsOneWidget);
      expect(k('reporte_estudiante_1'), findsOneWidget);
      expect(k('reporte_estudiante_3'), findsOneWidget);
      expect(find.text('Matrícula retirada'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'reporte_solo_riesgo');
      expect(k('reporte_estudiante_1'), findsNothing);
      expect(k('reporte_estudiante_2'), findsOneWidget);
      await toc(t, 'reporte_solo_riesgo');
      // rango
      await escribir(t, 'reporte_desde', '10/11/2026');
      await escribir(t, 'reporte_hasta', '01/11/2026');
      await toc(t, 'reporte_aplicar');
      expect(k('reporte_error_rango'), findsOneWidget);
      await escribir(t, 'reporte_hasta', '12/11/2026');
      await toc(t, 'reporte_aplicar');
      final q = api.consultas['/api/asignaturas/11/reportes/asistencia']!;
      expect(q['desde'], DateTime(2026, 11, 10).toUtc().toIso8601String());
      expect(q['hasta'], DateTime(2026, 11, 13).toUtc().toIso8601String());
      expect(q['desde'], endsWith('Z'));
      sinErrores(t);
      // 400 del servidor
      await escribir(t, 'reporte_desde', '01/01/2020');
      await escribir(t, 'reporte_hasta', '01/06/2020');
      await toc(t, 'reporte_aplicar');
      expect(find.text('El rango no puede superar 366 dias.'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'reporte_limpiar');
      expect(k('reporte_totales'), findsOneWidget);
      // exportar
      await toc(t, 'reporte_exportar');
      expect(salida.guardados.keys, ['asistencia-detalle-asignatura-11.csv']);
      expect(salida.guardados.values.first.take(3), [0xEF, 0xBB, 0xBF]);
      expect(salida.compartidos, hasLength(1));
      expect(find.text('Archivo listo: asistencia-detalle-asignatura-11.csv'), findsOneWidget);
      api.limite = true;
      await toc(t, 'reporte_exportar');
      expect(find.textContaining('Acote el rango de fechas'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'dialogo_error_cerrar');
      api.limite = false;
      // historial
      await toc(t, 'reporte_estudiante_2');
      expect(k('historial_estudiante'), findsOneWidget);
      expect(k('historial_indicadores'), findsOneWidget);
      expect(k('registro_4'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'historial_exportar');
      expect(api.consultas['/api/estudiantes/2/historial-asistencia.csv']!['asignaturaId'], 11);
      await toc(t, 'boton_volver');
      await toc(t, 'reporte_estudiante_3');
      expect(k('historial_sin_registros'), findsOneWidget);
      sinErrores(t);
    });
  }

  testWidgets('tabla en pantalla ancha', (t) async {
    await montarF12(t, 'Docente');
    t.view.physicalSize = const Size(2700, 2340); // 900 dp
    await t.pumpAndSettle();
    await toc(t, 'nav_seccion');
    await toc(t, 'asignatura_11');
    await toc(t, 'tab_reportes');
    expect(k('reporte_tabla'), findsOneWidget);
    expect(k('reporte_estudiante_2'), findsOneWidget);
    sinErrores(t);
    await toc(t, 'reporte_estudiante_2');
    expect(k('historial_estudiante'), findsOneWidget);
  });

  test('nombre de Content-Disposition', () {
    expect(nombreDeContentDisposition('attachment; filename="a-1.csv"'), 'a-1.csv');
    expect(nombreDeContentDisposition('attachment; filename=../../x y.csv'), 'x_y.csv');
    expect(nombreDeContentDisposition('attachment; filename=raro'), 'raro.csv');
    expect(nombreDeContentDisposition(null), isNull);
  });
}

/// Salida que guarda directo en Descargas (como el celular): no debe abrirse la hoja de compartir.
class SalidaDescargasFalsa implements SalidaArchivos {
  final guardados = <String>[];
  final compartidos = <String>[];
  @override
  Future<String> guardar(String nombre, Uint8List bytes) async {
    guardados.add(nombre);
    return '$rutaDescargas$nombre';
  }

  @override
  Future<void> compartir(String ruta, String nombre) async => compartidos.add(ruta);
}
