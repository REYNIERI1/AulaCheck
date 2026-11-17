// QA Fase 10 - Inicios por rol con datos falsos, estados y distintivo simulado.
import 'dart:async';

import 'package:aulacheck/core/config/textos.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

String textoTarjeta(WidgetTester t, String key) => t
    .widgetList<Text>(find.descendant(of: k(key), matching: find.byType(Text)))
    .map((w) => w.data)
    .join(' | ');

void main() {
  group('Docente', () {
    testWidgets('resumen y lista de asignaturas', (t) async {
      await montar(t, apiFeliz('Docente'), almacen: almacenConSesion('Docente'));
      expect(find.text(Textos.bienvenida('Ana Demo')), findsOneWidget);
      // Tarjeta heroe: cifra grande, subtitulo y boton integrado; no navega.
      final hero = textoTarjeta(t, 'tarjeta_mis_asignaturas');
      expect(hero, contains(Textos.misAsignaturas));
      expect(hero, contains('2'));
      expect(hero, contains('asignaturas · 42 estudiantes'));
      expect(find.descendant(of: k('tarjeta_mis_asignaturas'), matching: k('inicio_crear_sesion')), findsOneWidget);
      await tocar(t, 'tarjeta_mis_asignaturas');
      expect(k('mis_asignaturas_docente'), findsNothing, reason: 'la linea no navega');
      await tocar(t, 'nav_seccion');
      expect(k('mis_asignaturas_docente'), findsOneWidget);
      expect(k('asignatura_11'), findsOneWidget);
      expect(k('asignatura_12'), findsOneWidget);
      expect(find.text('Programacion Movil I'), findsOneWidget);
      expect(find.text('${Textos.matriculados}: 30'), findsOneWidget);
    });

    testWidgets('estado vacio en inicio y en la lista', (t) async {
      await montar(t, apiFeliz('Docente', {
        '/api/docentes/me/asignaturas': (o) => resp(200, []),
      }), almacen: almacenConSesion('Docente'));
      expect(k('estado_vacio'), findsOneWidget);
      expect(find.text(Textos.sinAsignaturasDocente), findsOneWidget);
      expect(k('distintivo_simulado'), findsOneWidget);
      await tocar(t, 'nav_seccion');
      expect(find.text(Textos.sinAsignaturasDocente), findsOneWidget);
    });
  });

  group('Estudiante', () {
    testWidgets('porcentaje, conteos y "En riesgo" solo donde aplica', (t) async {
      await montar(t, apiFeliz('Estudiante'), almacen: almacenConSesion('Estudiante'));
      expect(k('resumen_21'), findsOneWidget);
      expect(k('resumen_22'), findsOneWidget);
      final a = textoTarjeta(t, 'resumen_21');
      expect(a, contains('72,5 %'));
      expect(a, contains('${Textos.sesiones}: 10 · ${Textos.asistidasDe(7, 10)}'));
      for (final c in ['Presente: 6', 'Tarde: 1', 'Ausente: 2', 'Justificado: 1']) {
        expect(a, contains(c));
      }
      expect(k('en_riesgo_21'), findsOneWidget);
      expect(k('en_riesgo_22'), findsNothing);
      expect(textoTarjeta(t, 'resumen_22'), contains('100 %'));
      expect(textoTarjeta(t, 'resumen_22'), contains('${Textos.sesiones}: 4 · ${Textos.asistidasDe(4, 4)}'));
    });

    testWidgets('sin asistencia: estado vacio', (t) async {
      await montar(t, apiFeliz('Estudiante', {
        '/api/estudiantes/me/resumen-asistencia': (o) => resp(200, []),
      }), almacen: almacenConSesion('Estudiante'));
      expect(find.text(Textos.sinAsistencia), findsOneWidget);
    });

    testWidgets('matriculas: lista en la seccion', (t) async {
      await montar(t, apiFeliz('Estudiante'), almacen: almacenConSesion('Estudiante'));
      await tocar(t, 'nav_seccion');
      expect(k('matricula_21'), findsOneWidget);
      expect(find.text('Activa'), findsOneWidget);
    });
  });

  group('Administrador', () {
    testWidgets('conteos y ultima sincronizacion', (t) async {
      final m = await montar(t, apiFeliz('Administrador'),
          almacen: almacenConSesion('Administrador'));
      expect(textoTarjeta(t, 'tarjeta_asignaturas'), contains('17'));
      expect(textoTarjeta(t, 'tarjeta_estudiantes'), contains('230'));
      expect(textoTarjeta(t, 'tarjeta_usuarios'), contains('4'));
      final s = textoTarjeta(t, 'tarjeta_canvas');
      expect(s, contains('${Textos.ultimaEjecucion}: Exitosa'));
      expect(s, contains('2026-III'));
      final q = m.api.llamadas.where((l) => l.path == '/api/asignaturas');
      expect(q, isNotEmpty);
      await tocar(t, 'tarjeta_canvas');
      expect(k('canvas_admin'), findsOneWidget);
      expect(k('sincronizacion_detalle'), findsOneWidget);
    });

    testWidgets('sin sincronizaciones', (t) async {
      await montar(t, apiFeliz('Administrador', {
        '/api/integraciones/canvas/sincronizaciones': (o) =>
            resp(200, {'items': [], 'total': 0, 'pagina': 1, 'tamano': 1}),
      }), almacen: almacenConSesion('Administrador'));
      expect(textoTarjeta(t, 'tarjeta_canvas'), contains(Textos.sinSincronizaciones));
    });
  });

  group('carga y error con Reintentar', () {
    const rutas = {
      'Administrador': '/api/asignaturas',
      'Docente': '/api/docentes/me/asignaturas',
      'Estudiante': '/api/estudiantes/me/resumen-asistencia',
    };
    for (final rol in roles) {
      testWidgets('$rol: cargando, luego error 500 y Reintentar funciona', (t) async {
        final pendiente = Completer<ResponseBody>();
        var n = 0;
        await montar(t, apiFeliz(rol, {
          rutas[rol]!: (o) => switch (++n) {
                1 => pendiente.future,
                _ => apiFeliz(rol)(o),
              },
        }), almacen: almacenConSesion(rol), asentar: false);
        await t.pump(const Duration(milliseconds: 100));
        expect(k('estado_cargando'), findsOneWidget);
        expect(k('distintivo_simulado'), findsOneWidget);
        pendiente.complete(resp(500, {}));
        await t.pumpAndSettle();
        expect(k('estado_error'), findsOneWidget);
        expect(find.text(Textos.errorServidor), findsOneWidget);
        await tocar(t, 'boton_reintentar');
        expect(k('estado_error'), findsNothing);
        expect(k(claveInicio[rol]!), findsOneWidget);
        expect(n, 2);
      });
    }

    testWidgets('error de red en el inicio: mensaje de red', (t) async {
      await montar(t, apiFeliz('Docente', {'/api/docentes/me/asignaturas': errorDeRed}),
          almacen: almacenConSesion('Docente'));
      expect(find.text(Textos.errorRed), findsOneWidget);
      expect(k('boton_reintentar'), findsOneWidget);
    });
  });

  group('distintivo "Datos simulados"', () {
    for (final rol in roles) {
      testWidgets('$rol: en el inicio y en el perfil', (t) async {
        await montar(t, apiFeliz(rol), almacen: almacenConSesion(rol));
        expect(k('distintivo_simulado'), findsOneWidget);
        expect(find.text(Textos.datosSimulados), findsOneWidget);
        await tocar(t, 'nav_perfil');
        expect(find.descendant(of: k('perfil'), matching: k('distintivo_simulado')),
            findsOneWidget);
      });
    }

    testWidgets('la UI no afirma una integracion real', (t) async {
      await montar(t, apiFeliz('Administrador'),
          almacen: almacenConSesion('Administrador'));
      final textos = t.widgetList<Text>(find.byType(Text)).map((w) => w.data ?? '');
      for (final x in textos) {
        expect(x.toLowerCase(), isNot(contains('integración real con')));
      }
      expect(t.widget<Tooltip>(find.descendant(
          of: k('distintivo_simulado'), matching: find.byType(Tooltip))).message,
          Textos.datosSimuladosDescripcion);
    });
  });

  testWidgets('Estudiante: 0 sesiones muestra "sin sesiones" sin % ni conteos; >0 si',
      (t) async {
    await montar(t, apiFeliz('Estudiante', {
      '/api/estudiantes/me/resumen-asistencia': (o) => resp(200, [
            {'asignatura': {'id': 31, 'codigo': 'IA1', 'nombre': 'IA'},
             'sesiones': 0, 'presentes': 0, 'tardes': 0, 'ausentes': 0,
             'justificados': 0, 'porcentajeAsistencia': 0,
             'porcentajeAsistenciaConJustificados': 0, 'enRiesgo': false},
            resumenEstudiante.first,
          ]),
    }), almacen: almacenConSesion('Estudiante'));
    expect(k('sin_sesiones_31'), findsOneWidget);
    expect(find.text(Textos.sinSesionesProcesadas), findsOneWidget);
    final cero = textoTarjeta(t, 'resumen_31');
    expect(cero, isNot(contains(Textos.asistencia)));
    expect(cero, isNot(contains('%')));
    expect(cero, isNot(contains('Presente')));
    expect(cero, isNot(contains(Textos.sesiones)));
    expect(k('sin_sesiones_21'), findsNothing);
    expect(textoTarjeta(t, 'resumen_21'), contains('72,5 %'));
    expect(textoTarjeta(t, 'resumen_21'), contains('Presente: 6'));
  });
}
