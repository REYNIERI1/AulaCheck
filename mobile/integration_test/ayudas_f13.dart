// QA Fase 13 - Ayudas adicionales (emulador exclusivo + API real, Zoom/Canvas SIMULADOS).
// La contrasena demo llega por --dart-define=QA_PASSWORD y nunca se imprime.
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:aulacheck/app.dart';
import 'package:aulacheck/features/auth/presentation/sesion_controller.dart';
import 'package:aulacheck/features/reportes/data/exportador_csv.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';

import 'ayudas_guiada.dart';

/// Guardado REAL en el directorio de la app (como `SalidaArchivosDispositivo`);
/// solo la hoja de compartir del sistema se sustituye por un registro.
class SalidaCaptura implements SalidaArchivos {
  final rutas = <String>[];
  int compartidos = 0;
  @override
  Future<String> guardar(String nombre, Uint8List bytes) async {
    final r = await const SalidaArchivosDispositivo().guardar(nombre, bytes);
    rutas.add(r);
    return r;
  }

  @override
  Future<void> compartir(String ruta, String nombre) async {
    compartidos++; // SIMULADO: no se abre la hoja de compartir.
  }
}

/// Como `iniciarComo`, pero con [salida] inyectada (solo guardar/compartir).
Future<void> iniciarConSalida(
    WidgetTester t, String usuario, SalidaArchivos salida) async {
  expect(clave, isNotEmpty, reason: 'Falta --dart-define=QA_PASSWORD');
  await initializeDateFormatting('es');
  await t.pumpWidget(ProviderScope(
    overrides: [salidaArchivosProvider.overrideWithValue(salida)],
    child: const AulaCheckApp(),
  ));
  await t.pumpAndSettle();
  await esperar(t, find.byWidgetPredicate((w) {
    final key = w.key;
    return key is ValueKey<String> &&
        (key.value == 'login' || key.value == 'barra_navegacion');
  }));
  if (k('login').evaluate().isEmpty) {
    await toc(t, 'nav_perfil');
    await toc(t, 'perfil_cerrar_sesion');
    await esperar(t, k('login'));
  }
  await escribir(t, 'login_email', '$usuario$dominio');
  await escribir(t, 'login_password', clave);
  await toc(t, 'login_submit');
  await esperar(t, k('barra_navegacion'));
}

/// Lee el archivo exportado (en el dispositivo), lo valida y lo publica en el
/// registro como base64 para compararlo en el host con la API y la base.
void publicarCsv(String etiqueta, String ruta, List<String> encabezados) {
  final f = File(ruta);
  final existe = f.existsSync();
  expect(existe, isTrue, reason: 'No existe $ruta');
  final bytes = f.readAsBytesSync();
  final bom =
      bytes.length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
  final texto = utf8.decode(bytes.skip(bom ? 3 : 0).toList());
  final lineas = texto.split('\r\n');
  final resto = texto.replaceAll('\r\n', '');
  final soloCrlf = !resto.contains('\n') && !resto.contains('\r');
  expect(bom, isTrue, reason: '$etiqueta sin BOM');
  final cab = lineas.first.replaceAll('"', '');
  dato('${etiqueta}_encabezadoEntreComillas', lineas.first.startsWith('"'));
  expect(cab, encabezados.join(','), reason: '$etiqueta encabezados');
  expect(soloCrlf, isTrue, reason: '$etiqueta sin CRLF puro');
  expect(texto.contains('@'), isFalse, reason: '$etiqueta contiene @ (correo)');
  dato(etiqueta, {
    'nombre': ruta.split(Platform.pathSeparator).last,
    'existe': existe,
    'bytes': bytes.length,
    'bom': bom,
    'crlf': soloCrlf,
    'filas': lineas.where((l) => l.isNotEmpty).length - 1,
    'b64': base64Encode(bytes),
  });
}

/// Estado de `GET /api/auth/me` con un token (solo el codigo HTTP).
Future<int> estadoConToken(String token) async {
  final dio = Dio(BaseOptions(
    baseUrl: 'http://10.0.2.2:5250',
    validateStatus: (_) => true,
    connectTimeout: const Duration(seconds: 10),
  ));
  final r = await dio.get<Object?>('/api/auth/me',
      options: Options(headers: {'Authorization': 'Bearer $token'}));
  return r.statusCode ?? 0;
}

String tokenActual(WidgetTester t) {
  final c = ProviderScope.containerOf(t.element(find.byType(AulaCheckApp)));
  final e = c.read(sesionControllerProvider);
  return (e as SesionAutenticada).sesion.accessToken;
}

String fechaLocal(DateTime d) => '${dosDigitos(d.day)}/${dosDigitos(d.month)}/${d.year}';
