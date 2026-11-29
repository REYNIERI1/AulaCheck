// Pantalla de carga ilustrada y bienvenida breve tras iniciar sesion.
import 'dart:async';

import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

void main() {
  testWidgets('Al iniciar sesion aparece la bienvenida y luego se va sola', (t) async {
    await montar(t, apiFeliz('Docente'));
    expect(k('login'), findsOneWidget);
    expect(k('bienvenida'), findsNothing);
    await escribirLogin(t);
    await t.ensureVisible(k('login_submit'));
    await t.tap(k('login_submit'));
    // Se muestra un instante: se avanza poco tiempo y debe estar presente.
    await t.pump();
    await t.pump(const Duration(milliseconds: 600));
    expect(k('bienvenida'), findsOneWidget);
    // Los toques no se bloquean y al terminar la animacion desaparece.
    await t.pumpAndSettle();
    expect(k('bienvenida'), findsNothing);
    expect(k('inicio_docente'), findsOneWidget);
    sinErrores(t);
  });

  testWidgets('Con sesion guardada NO se muestra la bienvenida', (t) async {
    await montar(t, apiFeliz('Docente'), almacen: almacenConSesion('Docente'));
    expect(k('inicio_docente'), findsOneWidget);
    expect(k('bienvenida'), findsNothing);
  });

  testWidgets('El splash tiene fondo ilustrado y la marca', (t) async {
    final libera = Completer<void>();
    await montar(
      t,
      apiFeliz('Docente', {
        '/api/auth/me': (o) async {
          await libera.future;
          return resp(200, perfil('Docente'));
        },
      }),
      almacen: almacenConSesion('Docente'),
      asentar: false,
    );
    expect(k('splash'), findsOneWidget);
    expect(k('splash_fondo'), findsOneWidget);
    expect(k('splash_marca'), findsOneWidget);
    expect(k('estado_cargando'), findsOneWidget);
    libera.complete();
    await t.pumpAndSettle();
    expect(k('inicio_docente'), findsOneWidget);
  });
}
