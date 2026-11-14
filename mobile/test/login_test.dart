// QA Fase 10 - Login: validacion, errores de la API y exito por rol.
import 'dart:async';
import 'dart:convert';

import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/storage/sesion_segura.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

void main() {
  group('validacion local (sin llamadas a la API)', () {
    final casos = <(String, String, String)>[
      ('', 'x', Textos.validacionCorreoObligatorio),
      ('   ', 'x', Textos.validacionCorreoObligatorio),
      ('sin-arroba', 'x', Textos.validacionCorreoFormato),
      ('a@b', 'x', Textos.validacionCorreoFormato),
      ('a b@c.d', 'x', Textos.validacionCorreoFormato),
      ('${'a' * 252}@b.co', 'x', Textos.validacionCorreoLargo),
      ('demo@uth.test', '', Textos.validacionContrasenaObligatoria),
      ('demo@uth.test', 'x' * 129, Textos.validacionContrasenaLarga),
    ];
    for (final (correo, clave, msg) in casos) {
      testWidgets('correo="${correo.length > 20 ? '${correo.length} chars' : correo}" '
          'clave=${clave.length} chars -> $msg', (t) async {
        final m = await montar(t, apiFeliz('Docente'));
        await enviarLogin(t, correo: correo, clave: clave);
        expect(find.text(msg), findsOneWidget);
        expect(m.api.llamadas, isEmpty);
      });
    }

    testWidgets('la contrasena no se recorta (espacios se envian tal cual)', (t) async {
      String? enviada;
      await montar(t, apiFeliz('Docente', {
        '/api/auth/login': (o) {
          enviada = (o.data is String ? jsonDecode(o.data as String) : o.data)['password']
              as String;
          return resp(200, loginOk('Docente'));
        },
      }));
      await enviarLogin(t, correo: '  demo@uth.test  ', clave: ' a b ');
      expect(enviada, ' a b ');
      expect(k('inicio_docente'), findsOneWidget);
    });
  });

  testWidgets('mostrar u ocultar la contrasena', (t) async {
    await montar(t, apiFeliz('Docente'));
    EditableText campo() => t.widget<EditableText>(
        find.descendant(of: k('login_password'), matching: find.byType(EditableText)));
    expect(campo().obscureText, isTrue);
    expect(find.byTooltip(Textos.loginMostrarContrasena), findsOneWidget);
    await t.tap(k('login_toggle_password'));
    await t.pump();
    expect(campo().obscureText, isFalse);
    expect(find.byTooltip(Textos.loginOcultarContrasena), findsOneWidget);
    await t.tap(k('login_toggle_password'));
    await t.pump();
    expect(campo().obscureText, isTrue);
  });

  testWidgets('boton deshabilitado e indicador mientras envia; sin doble envio',
      (t) async {
    final pendiente = Completer<ResponseBody>();
    final m = await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) => pendiente.future,
    }));
    await enviarLogin(t, asentar: false);
    await t.pump(const Duration(milliseconds: 100));
    expect(m.api.a('/api/auth/login').length, 1);
    expect(k('login_progreso'), findsOneWidget);
    expect(botonHabilitado(t, 'login_submit'), isFalse);
    expect(t.widget<TextField>(find.descendant(
        of: k('login_email'), matching: find.byType(TextField))).enabled, isFalse);
    await t.tap(k('login_submit'), warnIfMissed: false);
    await t.pump(const Duration(milliseconds: 100));
    expect(m.api.a('/api/auth/login').length, 1);
    pendiente.complete(resp(200, loginOk('Docente')));
    await t.pumpAndSettle();
    expect(k('inicio_docente'), findsOneWidget);
  });

  testWidgets('401: credenciales incorrectas y se limpia la contrasena', (t) async {
    final m = await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) => resp(401, {'detail': 'Credenciales invalidas.'}),
    }));
    await enviarLogin(t);
    expect(find.text(Textos.credencialesIncorrectas), findsOneWidget);
    expect(t.widget<TextField>(find.descendant(
        of: k('login_password'), matching: find.byType(TextField))).controller!.text,
        isEmpty);
    expect(m.almacen.datos, isEmpty);
    expect(k('login'), findsOneWidget);
  });

  testWidgets('429: cuenta regresiva de Retry-After y boton bloqueado', (t) async {
    var n = 0;
    await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) => ++n == 1
          ? resp(429, {'detail': 'x'}, {'retry-after': ['3']})
          : resp(200, loginOk('Docente')),
    }));
    await enviarLogin(t);
    expect(find.text('${Textos.demasiadosIntentos} ${Textos.podraIntentar(3)}'),
        findsOneWidget);
    expect(botonHabilitado(t, 'login_submit'), isFalse);
    await t.pump(const Duration(seconds: 1));
    expect(find.text('${Textos.demasiadosIntentos} ${Textos.podraIntentar(2)}'),
        findsOneWidget);
    await t.pump(const Duration(seconds: 2));
    expect(botonHabilitado(t, 'login_submit'), isTrue);
    expect(find.textContaining('Podrá intentarlo'), findsNothing);
    await t.tap(k('login_submit'));
    await t.pumpAndSettle();
    expect(k('inicio_docente'), findsOneWidget);
  });

  testWidgets('400 con errores por campo: se muestran bajo cada campo', (t) async {
    await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) => resp(400, {
            'title': 'Validacion',
            'errors': {
              'Email': ['El correo no es valido segun el servidor.'],
              'Password': ['La contrasena es demasiado corta.'],
            },
          }),
    }));
    await enviarLogin(t);
    expect(find.text(Textos.revisarDatos), findsOneWidget);
    expect(find.text('El correo no es valido segun el servidor.'), findsOneWidget);
    expect(find.text('La contrasena es demasiado corta.'), findsOneWidget);
  });

  testWidgets('error de red: mensaje y se conserva el formulario', (t) async {
    await montar(t, apiFeliz('Docente', {'/api/auth/login': errorDeRed}));
    await enviarLogin(t);
    expect(find.text(Textos.errorRed), findsOneWidget);
    expect(find.text('demo@uth.test'), findsOneWidget);
    expect(botonHabilitado(t, 'login_submit'), isTrue);
  });

  testWidgets('500: mensaje de error del servidor', (t) async {
    await montar(t, apiFeliz('Docente', {'/api/auth/login': (o) => resp(500, {})}));
    await enviarLogin(t);
    expect(find.text(Textos.errorServidor), findsOneWidget);
  });

  testWidgets('login 200 con rol desconocido: no entra y avisa', (t) async {
    final m = await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) =>
          resp(200, {...loginOk('Docente'), 'user': {...usuario('X'), 'rol': 'Root'}}),
    }));
    await enviarLogin(t);
    expect(find.text(Textos.rolNoValido), findsOneWidget);
    expect(m.almacen.datos, isEmpty);
    expect(m.api.a('/api/auth/logout'), isNotEmpty);
  });

  for (final rol in roles) {
    testWidgets('exito como $rol: inicio correcto y token en el almacen seguro',
        (t) async {
      final m = await montar(t, apiFeliz(rol));
      await enviarLogin(t);
      expect(k(claveInicio[rol]!), findsOneWidget);
      expect(k('login'), findsNothing);
      expect(m.almacen.datos[SesionSegura.kToken], tokenDe(rol));
      expect(DateTime.parse(m.almacen.datos[SesionSegura.kExpiraEn]!),
          ahoraFijo.add(const Duration(hours: 1)));
      final u = jsonDecode(m.almacen.datos[SesionSegura.kUsuario]!) as Map;
      expect(u['rol'], rol);
      expect(m.almacen.datos.values.join(), isNot(contains(contrasenaSecreta)));
    });
  }

  testWidgets('expiracion efectiva: la menor entre expiresAtUtc y expiresInSeconds',
      (t) async {
    final m = await montar(t, apiFeliz('Docente', {
      '/api/auth/login': (o) => resp(200, {...loginOk('Docente'), 'expiresInSeconds': 600}),
    }));
    await enviarLogin(t);
    expect(DateTime.parse(m.almacen.datos[SesionSegura.kExpiraEn]!),
        ahoraFijo.add(const Duration(minutes: 10)));
  });
}
