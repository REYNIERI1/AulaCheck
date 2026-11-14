// QA Fase 10 - Seguridad (logs y Authorization) y accesibilidad/diseno
// (tema oscuro, escala de texto 1,5, Semantics).
import 'dart:async';

import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/network/api_cliente.dart';
import 'package:aulacheck/core/network/auth_interceptor.dart';
import 'package:aulacheck/app.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

/// Recorre login -> inicio -> seccion -> perfil -> logout.
Future<void> recorrido(WidgetTester t, String rol) async {
  await enviarLogin(t);
  expect(k(claveInicio[rol]!), findsOneWidget);
  await tocar(t, 'nav_seccion');
  await tocar(t, 'nav_perfil');
  await tocar(t, 'perfil_cerrar_sesion');
  expect(k('login'), findsOneWidget);
}

void main() {
  group('seguridad', () {
    for (final rol in roles) {
      testWidgets('$rol: token y contrasena nunca en logs (debugPrint ni print)',
          (t) async {
        final logs = <String>[];
        final original = debugPrint;
        debugPrint = (String? m, {int? wrapWidth}) => logs.add(m ?? '');
        debugPrint('sonda-captura');
        try {
          await runZoned(() async {
            // Incluye un error (401 en login) ademas del flujo feliz.
            final m = await montar(t, apiFeliz(rol, {
              '/api/auth/login': (o) => resp(401, {'detail': 'x'}),
            }));
            await enviarLogin(t);
            m.api.manejador = apiFeliz(rol);
            await recorrido(t, rol);
            print('sonda-print'); // ignore: avoid_print
          }, zoneSpecification: ZoneSpecification(
              print: (self, parent, zone, line) => logs.add(line)));
        } finally {
          debugPrint = original;
        }
        expect(logs, containsAll(['sonda-captura', 'sonda-print']));
        final todo = logs.join('\n');
        expect(todo, isNot(contains(tokenDe(rol))));
        expect(todo, isNot(contains(contrasenaSecreta)));
        expect(todo, isNot(contains('Bearer')));
      });
    }

    testWidgets('el cliente Dio no tiene LogInterceptor y si AuthInterceptor', (t) async {
      await montar(t, apiFeliz('Docente'));
      final c = ProviderScope.containerOf(t.element(find.byType(AulaCheckApp)));
      final its = c.read(dioProvider).interceptors;
      expect(its.whereType<LogInterceptor>(), isEmpty);
      expect(its.whereType<AuthInterceptor>(), hasLength(1));
    });

    for (final rol in roles) {
      testWidgets('$rol: toda peticion (salvo login) lleva Authorization Bearer',
          (t) async {
        final m = await montar(t, apiFeliz(rol));
        await recorrido(t, rol);
        await t.pumpAndSettle();
        expect(m.api.llamadas.length, greaterThan(3));
        for (final l in m.api.llamadas) {
          if (l.path == '/api/auth/login') {
            expect(l.authorization, isNull, reason: 'login sin token');
          } else {
            expect(l.authorization, 'Bearer ${tokenDe(rol)}', reason: '$l');
          }
        }
      });
    }
  });

  group('tema oscuro y escala de texto 1,5 sin desbordes', () {
    for (final tema in [ThemeMode.dark, ThemeMode.light]) {
      for (final escala in [1.0, 1.5]) {
        if (tema == ThemeMode.light && escala == 1.0) continue;
        for (final rol in roles) {
          testWidgets('${tema.name} x$escala $rol: login, inicio, seccion y perfil',
              (t) async {
            await montar(t, apiFeliz(rol, {
              // Fuerza el aviso y el error para que tambien se dibujen.
              '/api/auth/login': (o) => resp(401, {'detail': 'x'}),
            }), tema: tema, escala: escala);
            expect(Theme.of(t.element(k('login'))).brightness,
                tema == ThemeMode.dark ? Brightness.dark : Brightness.light);
            await enviarLogin(t);
            expect(k('login_error'), findsOneWidget);
            sinErrores(t);
            final m = await _relogin(t, rol);
            expect(m, isTrue);
            sinErrores(t);
            await tocar(t, 'nav_seccion');
            sinErrores(t);
            await tocar(t, 'nav_perfil');
            await t.ensureVisible(k('perfil_cerrar_todas'));
            await t.pumpAndSettle();
            sinErrores(t);
          });
        }
      }
    }

    testWidgets('dark x1.5: splash con error', (t) async {
      await montar(t, apiFeliz('Docente', {'/api/auth/me': (o) => resp(500, {})}),
          almacen: almacenConSesion('Docente'), tema: ThemeMode.dark, escala: 1.5);
      expect(k('splash_error'), findsOneWidget);
      sinErrores(t);
    });
  });

  group('Semantics', () {
    testWidgets('login: campos, toggle y boton con etiqueta', (t) async {
      final h = t.ensureSemantics();
      await montar(t, apiFeliz('Docente'));
      expect(t.getSemantics(k('login_submit')),
          isSemantics(label: Textos.loginEntrar, isButton: true, isEnabled: true));
      expect(t.getSemantics(k('login_toggle_password')),
          isSemantics(tooltip: Textos.loginMostrarContrasena, isButton: true));
      expect(find.bySemanticsLabel(RegExp(Textos.loginCorreo)), findsWidgets);
      expect(find.bySemanticsLabel(RegExp(Textos.loginContrasena)), findsWidgets);
      await expectLater(t, meetsGuideline(labeledTapTargetGuideline));
      await expectLater(t, meetsGuideline(androidTapTargetGuideline));
      h.dispose();
    });

    for (final rol in roles) {
      testWidgets('$rol: barra, distintivo, perfil y botones de cierre', (t) async {
        final h = t.ensureSemantics();
        await montar(t, apiFeliz(rol), almacen: almacenConSesion(rol));
        expect(find.bySemanticsLabel(RegExp(RegExp.escape(Textos.datosSimulados))), findsOneWidget);
        for (final l in [Textos.navInicio, Textos.navPerfil]) {
          expect(find.bySemanticsLabel(RegExp(l)), findsWidgets);
        }
        await expectLater(t, meetsGuideline(labeledTapTargetGuideline));
        if (rol == 'Estudiante') {
          expect(find.bySemanticsLabel(RegExp(Textos.enRiesgo)), findsOneWidget);
          expect(find.bySemanticsLabel(RegExp('Presente: 6')), findsOneWidget);
        }
        await tocar(t, 'nav_perfil');
        expect(t.getSemantics(k('perfil_cerrar_sesion')),
            isSemantics(label: Textos.cerrarSesion, isButton: true));
        expect(t.getSemantics(k('perfil_cerrar_todas')),
            isSemantics(label: Textos.cerrarTodas, isButton: true));
        await expectLater(t, meetsGuideline(labeledTapTargetGuideline));
        await expectLater(t, meetsGuideline(androidTapTargetGuideline));
        h.dispose();
      });
    }

    testWidgets('error con boton Reintentar etiquetado', (t) async {
      final h = t.ensureSemantics();
      await montar(t, apiFeliz('Docente', {'/api/docentes/me/asignaturas': errorDeRed}),
          almacen: almacenConSesion('Docente'));
      expect(t.getSemantics(k('boton_reintentar')),
          isSemantics(label: Textos.reintentar, isButton: true));
      h.dispose();
    });
  });
}

/// Segundo intento de login exitoso tras el 401 forzado.
Future<bool> _relogin(WidgetTester t, String rol) async {
  final c = ProviderScope.containerOf(t.element(find.byType(AulaCheckApp)));
  final api = c.read(httpClientAdapterProvider)! as ApiFalsa;
  api.manejador = apiFeliz(rol);
  await enviarLogin(t);
  return k(claveInicio[rol]!).evaluate().isNotEmpty;
}
