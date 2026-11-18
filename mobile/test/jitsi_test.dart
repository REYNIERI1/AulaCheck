// Integracion real con Jitsi: botones del docente, ingreso del estudiante y apertura del enlace.
// Los simuladores de Canvas y Zoom siguen disponibles (se comprueba que el boton simulado sigue ahi).
import 'package:aulacheck/features/zoom/presentation/unirse_reunion.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';
import 'helpers/backend_fase11.dart';

Map<String, dynamic> reunionJitsi() => {
      'id': 9, 'sesionId': 5, 'proveedor': 'JitsiJaaS', 'idReunionExterna': 'aulacheck-s5-0a1b2c3d',
      'creadaEnUtc': '2026-11-13T15:00:00Z', 'eventos': 0, 'simulada': false,
    };

void main() {
  testWidgets('Docente: crea la reunion real y entra como moderador; el simulador sigue disponible', (t) async {
    final b = Backend();
    var real = false;
    final abiertas = <Uri>[];
    await montar(
      t,
      (o) {
        if (o.path == '/api/sesiones/5/reunion/jitsi') {
          real = true;
          return resp(201, reunionJitsi());
        }
        if (o.path == '/api/sesiones/5/reunion/jitsi/unirse') {
          return resp(200, {'url': 'https://8x8.vc/app/aulacheck-s5-0a1b2c3d?jwt=a.b.c', 'sala': 'aulacheck-s5-0a1b2c3d', 'moderador': true, 'proveedor': 'JitsiJaaS'});
        }
        if (real && o.path == '/api/sesiones/5/reunion') return resp(200, reunionJitsi());
        return b.manejar(o, 'Docente');
      },
      almacen: almacenConSesion('Docente'),
      overrides: [
        lanzadorUrlProvider.overrideWithValue((u) async {
          abiertas.add(u);
          return true;
        }),
      ],
    );
    await tocar(t, 'nav_seccion');
    await tocar(t, 'asignatura_11');
    await tocar(t, 'sesion_5');
    expect(k('reunion_crear'), findsOneWidget, reason: 'el simulador de Zoom se conserva');
    expect(k('reunion_crear_jitsi'), findsOneWidget);
    await tocar(t, 'reunion_crear_jitsi');
    expect(k('distintivo_real'), findsOneWidget);
    expect(k('jitsi_ayuda'), findsOneWidget);
    expect(k('simulador_escenario'), findsNothing, reason: 'la reunion real no usa el simulador');
    await tocar(t, 'jitsi_unirme');
    expect(abiertas, hasLength(1));
    expect(abiertas.single.host, '8x8.vc');
    sinErrores(t);
  });

  testWidgets('Estudiante: ve la clase en curso y se une desde la app', (t) async {
    final abiertas = <Uri>[];
    final m = await montar(
      t,
      apiFeliz('Estudiante', {
        '/api/estudiantes/me/sesiones-en-curso': (o) => resp(200, [
              {'sesionId': 31, 'asignaturaId': 21, 'codigoAsignatura': 'PM1', 'nombreAsignatura': 'Programacion Movil I', 'titulo': 'Clase 5', 'inicioRealUtc': '2026-11-13T15:00:00Z'},
            ]),
        '/api/sesiones/31/reunion/jitsi/unirse': (o) => resp(200, {'url': 'https://8x8.vc/app/sala-31?jwt=x.y.z', 'sala': 'sala-31', 'moderador': false, 'proveedor': 'JitsiJaaS'}),
      }),
      almacen: almacenConSesion('Estudiante'),
      overrides: [
        lanzadorUrlProvider.overrideWithValue((u) async {
          abiertas.add(u);
          return true;
        }),
      ],
    );
    expect(k('clases_en_curso'), findsOneWidget);
    await tocar(t, 'unirme_31');
    expect(m.api.a('/api/sesiones/31/reunion/jitsi/unirse').length, 1);
    expect(abiertas.single.queryParameters['jwt'], 'x.y.z');
    sinErrores(t);
  });

  testWidgets('Estudiante sin clases en curso: no aparece la tarjeta', (t) async {
    await montar(
      t,
      apiFeliz('Estudiante', {'/api/estudiantes/me/sesiones-en-curso': (o) => resp(200, [])}),
      almacen: almacenConSesion('Estudiante'),
    );
    expect(k('inicio_estudiante'), findsOneWidget);
    expect(k('clases_en_curso'), findsNothing);
  });

  testWidgets('Docente: si la app de Jitsi no abre, se avisa sin romper', (t) async {
    final b = Backend()..reunion = true;
    await montar(
      t,
      (o) {
        if (o.path == '/api/sesiones/5/reunion') return resp(200, reunionJitsi());
        if (o.path == '/api/sesiones/5/reunion/jitsi/unirse') {
          return resp(200, {'url': 'https://8x8.vc/app/s?jwt=a.b.c', 'sala': 's', 'moderador': true, 'proveedor': 'JitsiJaaS'});
        }
        return b.manejar(o, 'Docente');
      },
      almacen: almacenConSesion('Docente'),
      overrides: [lanzadorUrlProvider.overrideWithValue((u) async => false)],
    );
    await tocar(t, 'nav_seccion');
    await tocar(t, 'asignatura_11');
    await tocar(t, 'sesion_5');
    await tocar(t, 'jitsi_unirme');
    expect(find.textContaining('Jitsi Meet'), findsWidgets);
    sinErrores(t);
  });
}
