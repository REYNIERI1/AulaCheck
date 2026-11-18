// Utilidades de QA (Fase 10): API falsa (adaptador Dio), almacen en memoria,
// reloj fijo y montaje de la app completa sin dispositivo.
import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:aulacheck/app.dart';
import 'package:aulacheck/core/network/api_cliente.dart';
import 'package:aulacheck/core/storage/almacen_seguro.dart';
import 'package:aulacheck/core/storage/sesion_segura.dart';
import 'package:aulacheck/core/time/reloj.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';

/// Instante fijo de las pruebas.
final ahoraFijo = DateTime.utc(2026, 11, 13, 15);

class RelojFijo extends Reloj {
  RelojFijo(this.ahora);
  DateTime ahora;
  @override
  DateTime ahoraUtc() => ahora;
}

/// Peticion registrada por la API falsa (sin cuerpos).
class Llamada {
  Llamada(this.metodo, this.path, this.authorization);
  final String metodo;
  final String path;
  final String? authorization;
  @override
  String toString() => '$metodo $path';
}

typedef Manejador = FutureOr<ResponseBody> Function(RequestOptions o);

/// Adaptador HTTP falso. Conserva el AuthInterceptor real de la app.
class ApiFalsa implements HttpClientAdapter {
  ApiFalsa(this.manejador);
  Manejador manejador;
  final llamadas = <Llamada>[];

  Iterable<Llamada> a(String path) => llamadas.where((l) => l.path == path);

  @override
  Future<ResponseBody> fetch(
      RequestOptions o, Stream<Uint8List>? s, Future<void>? c) async {
    llamadas.add(Llamada(o.method, o.path, o.headers['Authorization'] as String?));
    return manejador(o);
  }

  @override
  void close({bool force = false}) {}
}

ResponseBody resp(int status, [Object? body, Map<String, List<String>>? headers]) =>
    ResponseBody.fromString(body == null ? '' : jsonEncode(body), status,
        headers: {
          Headers.contentTypeHeader: ['application/json'],
          ...?headers,
        });

Never errorDeRed(RequestOptions o) => throw DioException(
    requestOptions: o, type: DioExceptionType.connectionError, error: 'red');

const roles = ['Administrador', 'Docente', 'Estudiante'];
const claveInicio = {
  'Administrador': 'inicio_administrador',
  'Docente': 'inicio_docente',
  'Estudiante': 'inicio_estudiante',
};

String tokenDe(String rol) => 'tok-secreto-$rol';
const contrasenaSecreta = 'Clave-Super-Secreta-123';

Map<String, dynamic> usuario(String rol) =>
    {'id': 1, 'email': 'demo@uth.test', 'nombreCompleto': 'Ana Demo', 'rol': rol};

Map<String, dynamic> loginOk(String rol) => {
      'accessToken': tokenDe(rol),
      'tokenType': 'Bearer',
      'expiresAtUtc': ahoraFijo.add(const Duration(hours: 1)).toIso8601String(),
      'expiresInSeconds': 3600,
      'user': usuario(rol),
    };

Map<String, dynamic> perfil(String rol) => {
      ...usuario(rol),
      'activo': true,
      'ultimoAccesoUtc': '2026-11-12T10:00:00Z',
      'docente': rol == 'Docente'
          ? {'id': 3, 'codigoEmpleado': 'EMP-007', 'departamento': 'Informatica'}
          : null,
      'estudiante': rol == 'Estudiante'
          ? {'id': 2, 'numeroCuenta': '20261001', 'emailInstitucional': 'ana@uth.test'}
          : null,
    };

final asignaturasDocente = [
  {'id': 11, 'codigo': 'PM1', 'nombre': 'Programacion Movil I', 'seccion': 'A',
   'periodo': '2026-III', 'estudiantesMatriculados': 30},
  {'id': 12, 'codigo': 'BD2', 'nombre': 'Bases de Datos II', 'seccion': 'B',
   'periodo': '2026-III', 'estudiantesMatriculados': 12},
];

final resumenEstudiante = [
  {'asignatura': {'id': 21, 'codigo': 'PM1', 'nombre': 'Programacion Movil I'},
   'sesiones': 10, 'presentes': 6, 'tardes': 1, 'ausentes': 2, 'justificados': 1,
   'porcentajeAsistencia': 72.5, 'porcentajeAsistenciaConJustificados': 80.0,
   'enRiesgo': true},
  {'asignatura': {'id': 22, 'codigo': 'BD2', 'nombre': 'Bases de Datos II'},
   'sesiones': 4, 'presentes': 4, 'tardes': 0, 'ausentes': 0, 'justificados': 0,
   'porcentajeAsistencia': 100, 'porcentajeAsistenciaConJustificados': 100,
   'enRiesgo': false},
];

final sincronizacion = {
  'items': [
    {'id': 5, 'proveedor': 'CanvasSimulator', 'periodo': '2026-III',
     'inicioUtc': '2026-11-11T19:00:00Z', 'finUtc': '2026-11-11T19:01:00Z',
     'resultado': 'Exitosa', 'resumen': {'cursos': {'creados': 2}},
     'errores': [], 'advertencias': []}
  ],
  'total': 1, 'pagina': 1, 'tamano': 1,
};

/// API "feliz" para cualquier rol. `extra` tiene prioridad por ruta.
Manejador apiFeliz(String rol, [Map<String, Manejador> extra = const {}]) => (o) {
      final e = extra[o.path];
      if (e != null) return e(o);
      switch (o.path) {
        case '/api/auth/login':
          return resp(200, loginOk(rol));
        case '/api/auth/me':
          return resp(200, perfil(rol));
        case '/api/asignaturas':
          return resp(200, {'items': [], 'total': 17, 'pagina': 1, 'tamano': 1});
        case '/api/estudiantes':
          return resp(200, {'items': [], 'total': 230, 'pagina': 1, 'tamano': 1});
        case '/api/usuarios':
          return resp(200, [{}, {}, {}, {}]);
        case '/api/integraciones/canvas/sincronizaciones':
          return resp(200, sincronizacion);
        case '/api/docentes/me/asignaturas':
          return resp(200, asignaturasDocente);
        case '/api/estudiantes/me/resumen-asistencia':
          return resp(200, resumenEstudiante);
        case '/api/estudiantes/me/matriculas':
          return resp(200, [
            {'asignaturaId': 21, 'codigo': 'PM1', 'nombre': 'Programacion Movil I',
             'seccion': 'A', 'periodo': '2026-III', 'estado': 'Activa'}
          ]);
        case '/api/auth/logout':
        case '/api/auth/logout-all':
          return resp(204);
      }
      return resp(404, {'detail': 'no encontrado'});
    };

/// Almacen con una sesion guardada (expira en [vence]).
AlmacenEnMemoria almacenConSesion(String rol, {DateTime? vence}) =>
    AlmacenEnMemoria({
      SesionSegura.kToken: tokenDe(rol),
      SesionSegura.kExpiraEn:
          (vence ?? ahoraFijo.add(const Duration(hours: 1))).toIso8601String(),
      SesionSegura.kUsuario: jsonEncode(usuario(rol)),
    });

class Montaje {
  Montaje(this.api, this.almacen, this.reloj);
  final ApiFalsa api;
  final AlmacenEnMemoria almacen;
  final RelojFijo reloj;
}

/// Telefono de 360x780 dp. Restaura la vista al terminar.
void usarTelefono(WidgetTester t, {double escala = 1}) {
  t.view.physicalSize = const Size(1080, 2340);
  t.view.devicePixelRatio = 3;
  t.platformDispatcher.textScaleFactorTestValue = escala;
  addTearDown(t.view.reset);
  addTearDown(t.platformDispatcher.clearAllTestValues);
}

/// Monta la app completa. Si [asentar] es false solo bombea unos frames
/// (para estados de carga con animaciones infinitas).
Future<Montaje> montar(
  WidgetTester t,
  Manejador manejador, {
  AlmacenEnMemoria? almacen,
  ThemeMode tema = ThemeMode.light,
  double escala = 1,
  DateTime? ahora,
  bool asentar = true,
  List<Override> overrides = const [],
}) async {
  usarTelefono(t, escala: escala);
  final api = ApiFalsa(manejador);
  final mem = almacen ?? AlmacenEnMemoria();
  final reloj = RelojFijo(ahora ?? ahoraFijo);
  await t.pumpWidget(ProviderScope(
    overrides: [
      almacenSeguroProvider.overrideWithValue(mem),
      httpClientAdapterProvider.overrideWithValue(api),
      relojProvider.overrideWithValue(reloj),
      ...overrides,
    ],
    child: AulaCheckApp(themeMode: tema),
  ));
  if (asentar) {
    await t.pumpAndSettle();
  } else {
    await t.pump();
    await t.pump();
  }
  return Montaje(api, mem, reloj);
}

Finder k(String key) => find.byKey(Key(key));

Future<void> escribirLogin(WidgetTester t,
    {String correo = 'demo@uth.test', String clave = contrasenaSecreta}) async {
  await t.enterText(k('login_email'), correo);
  await t.enterText(k('login_password'), clave);
}

Future<void> enviarLogin(WidgetTester t,
    {String correo = 'demo@uth.test',
    String clave = contrasenaSecreta,
    bool asentar = true}) async {
  await escribirLogin(t, correo: correo, clave: clave);
  await t.ensureVisible(k('login_submit'));
  await t.tap(k('login_submit'));
  if (asentar) {
    await t.pumpAndSettle();
  } else {
    await t.pump();
  }
}

Future<void> tocar(WidgetTester t, String key) async {
  await t.ensureVisible(k(key));
  await t.pumpAndSettle();
  await t.tap(k(key));
  await t.pumpAndSettle();
}

bool botonHabilitado(WidgetTester t, String key) =>
    // dynamic: sirve para ButtonStyleButton y para BotonAccion (Fase 11).
    (t.widget(k(key)) as dynamic).onPressed != null;

/// Falla con el detalle completo (widget y archivo) si hubo una excepcion,
/// p. ej. un desborde de RenderFlex.
void sinErrores(WidgetTester t) {
  final e = t.takeException();
  expect(e, isNull,
      reason: e is FlutterError ? e.toStringDeep() : e?.toString());
}
