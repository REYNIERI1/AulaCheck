// QA Fase 11 - Utilidades de la prueba guiada (emulador exclusivo + API real).
// La contrasena demo llega por --dart-define=QA_PASSWORD y nunca se imprime.
// Canvas y Zoom son SIMULADOS: la prueba usa el simulador del backend.
import 'dart:convert';

import 'package:aulacheck/main.dart' as app;
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

const clave = String.fromEnvironment('QA_PASSWORD');
const tituloSesion = String.fromEnvironment('QA_TITULO', defaultValue: '[QA] F11 guiada');
const codigoAsignatura = String.fromEnvironment('QA_ASIGNATURA', defaultValue: 'DEMO-IS1');
const dominio = '@demo.aulacheck.test';

Finder k(String key) => find.byKey(Key(key));

/// Claves (String) presentes que empiezan con [prefijo].
List<String> claves(WidgetTester t, String prefijo) => t
    .widgetList(find.byWidgetPredicate((w) {
      final key = w.key;
      return key is ValueKey<String> && key.value.startsWith(prefijo);
    }))
    .map((w) => (w.key! as ValueKey<String>).value)
    .toSet()
    .toList()
  ..sort();

String textosDe(WidgetTester t, Finder raiz) => t
    .widgetList<Text>(find.descendant(of: raiz, matching: find.byType(Text), matchRoot: true))
    .map((w) => w.data ?? w.textSpan?.toPlainText() ?? '')
    .join(' | ');

/// Linea que recoge el script para comparar con la base de datos.
void dato(String nombre, Object? valor) {
  // ignore: avoid_print
  print('QA_DATO ${jsonEncode({nombre: valor})}');
}

Future<void> esperar(WidgetTester t, Finder f,
    {Duration limite = const Duration(seconds: 40)}) async {
  final fin = DateTime.now().add(limite);
  while (f.evaluate().isEmpty) {
    if (DateTime.now().isAfter(fin)) {
      fail('No aparecio a tiempo: $f');
    }
    await t.pump(const Duration(milliseconds: 250));
  }
  await t.pumpAndSettle();
}

/// Deja vencer los SnackBar (4 s) que pueden tapar un boton.
Future<void> sinAvisos(WidgetTester t) async {
  final fin = DateTime.now().add(const Duration(seconds: 10));
  while (find.byType(SnackBar).evaluate().isNotEmpty && DateTime.now().isBefore(fin)) {
    await t.pump(const Duration(milliseconds: 500));
  }
  await t.pumpAndSettle();
}

Future<void> tocarF(WidgetTester t, Finder f) async {
  await sinAvisos(t);
  await esperar(t, f);
  await t.ensureVisible(f.first);
  await t.pumpAndSettle();
  await t.tap(f.first);
  await t.pumpAndSettle();
}

Future<void> toc(WidgetTester t, String key) => tocarF(t, k(key));

Future<void> escribir(WidgetTester t, String key, String texto) async {
  await esperar(t, k(key));
  await t.ensureVisible(k(key));
  await t.pumpAndSettle();
  await t.enterText(k(key), texto);
  await t.pumpAndSettle();
}

/// Arranca la app real y deja la sesion iniciada como [usuario] (sin dominio).
Future<void> iniciarComo(WidgetTester t, String usuario) async {
  expect(clave, isNotEmpty, reason: 'Falta --dart-define=QA_PASSWORD');
  await app.main();
  await t.pumpAndSettle();
  await esperar(t, find.byWidgetPredicate((w) {
    final key = w.key;
    return key is ValueKey<String> &&
        (key.value == 'login' || key.value == 'barra_navegacion');
  }));
  if (k('login').evaluate().isEmpty) {
    // Quedo una sesion de una ejecucion anterior: se cierra.
    await toc(t, 'nav_perfil');
    await toc(t, 'perfil_cerrar_sesion');
    await esperar(t, k('login'));
  }
  await escribir(t, 'login_email', '$usuario$dominio');
  await escribir(t, 'login_password', clave);
  await toc(t, 'login_submit');
  await esperar(t, k('barra_navegacion'));
}

Future<void> cerrarSesion(WidgetTester t) async {
  while (k('boton_volver').evaluate().isNotEmpty) {
    await toc(t, 'boton_volver');
  }
  await toc(t, 'nav_perfil');
  await toc(t, 'perfil_cerrar_sesion');
  await esperar(t, k('login'));
}

/// Abre el detalle de la asignatura de la prueba desde la lista visible.
Future<void> abrirAsignatura(WidgetTester t) async {
  final tarjeta = find.ancestor(
      of: find.textContaining(codigoAsignatura),
      matching: find.byWidgetPredicate((w) {
        final key = w.key;
        return key is ValueKey<String> && key.value.startsWith('asignatura_');
      }));
  await tocarF(t, tarjeta);
  await esperar(t, k('detalle_asignatura'));
}

Future<void> abrirSesionQa(WidgetTester t) async {
  final tarjeta = find.ancestor(
      of: find.text(tituloSesion),
      matching: find.byWidgetPredicate((w) {
        final key = w.key;
        return key is ValueKey<String> && key.value.startsWith('sesion_');
      }));
  await tocarF(t, tarjeta);
  await esperar(t, k('detalle_sesion'));
}

String dosDigitos(int n) => n.toString().padLeft(2, '0');
