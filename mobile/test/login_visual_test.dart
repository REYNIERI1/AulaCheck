// Login con identidad UTH: renderiza sin overflow en pantallas pequenas.
import 'package:aulacheck/core/config/textos.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

void main() {
  testWidgets('login 360x640 sin overflow y con textos clave', (t) async {
    await montar(t, apiFeliz('Docente'));
    t.view.physicalSize = const Size(360, 640);
    t.view.devicePixelRatio = 1;
    await t.pumpAndSettle();
    expect(t.takeException(), isNull);
    expect(find.textContaining('Universidad Tecnol'), findsOneWidget);
    expect(find.text('CYBERFORCE'), findsOneWidget);
    expect(find.textContaining('AulaCheck'), findsWidgets);
    expect(find.text(Textos.loginSubtitulo), findsOneWidget);
    expect(find.text(Textos.loginEntrar), findsOneWidget);
    expect(k('login_ilustracion'), findsOneWidget);
    // Con teclado abierto (poco alto) tampoco desborda.
    t.view.physicalSize = const Size(360, 300);
    await t.pumpAndSettle();
    expect(t.takeException(), isNull);
  });
}
