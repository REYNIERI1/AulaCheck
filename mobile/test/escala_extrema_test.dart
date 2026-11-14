// QA Fase 10 (regresion) - Escala de texto 2,0 en pantalla de 320x640 dp.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

void main() {
  for (final tema in [ThemeMode.light, ThemeMode.dark]) {
    for (final rol in roles) {
      testWidgets('${tema.name} x2.0 320x640 $rol: inicio, seccion y perfil sin desbordes',
          (t) async {
        await montar(t, apiFeliz(rol), almacen: almacenConSesion(rol),
            tema: tema, escala: 2.0);
        t.view.physicalSize = const Size(960, 1920); // 320x640 dp con dpr 3
        await t.pumpAndSettle();
        expect(k(claveInicio[rol]!), findsOneWidget);
        sinErrores(t);
        if (rol == 'Estudiante') {
          await t.ensureVisible(k('resumen_22'));
          await t.pumpAndSettle();
          sinErrores(t);
        }
        await tocar(t, 'nav_seccion');
        sinErrores(t);
        await tocar(t, 'nav_perfil');
        expect(k('perfil_nombre'), findsOneWidget);
        await t.ensureVisible(k('perfil_cerrar_todas'));
        await t.pumpAndSettle();
        sinErrores(t);
      });
    }
  }

  testWidgets('x2.0 320x640: login con error visible', (t) async {
    await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) => resp(401, {'detail': 'x'}),
    }), escala: 2.0);
    t.view.physicalSize = const Size(960, 1920);
    await t.pumpAndSettle();
    await escribirLogin(t);
    await tocar(t, 'login_submit');
    await t.ensureVisible(k('login_error'));
    await t.pumpAndSettle();
    expect(k('login_error'), findsOneWidget);
    sinErrores(t);
  });
}
