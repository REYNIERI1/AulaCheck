// QA Fase 10 - Splash: sus caminos de verificacion de la sesion guardada.
import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/storage/sesion_segura.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

void main() {
  testWidgets('sin token: login sin aviso y sin llamadas a la API', (t) async {
    final m = await montar(t, apiFeliz('Docente'));
    expect(k('login'), findsOneWidget);
    expect(k('login_aviso_sesion'), findsNothing);
    expect(m.api.llamadas, isEmpty);
  });

  testWidgets('token vencido por exp (reloj falso): login, token borrado, sin /me',
      (t) async {
    final m = await montar(t, apiFeliz('Docente'),
        almacen: almacenConSesion('Docente',
            vence: ahoraFijo.subtract(const Duration(minutes: 1))));
    expect(k('login'), findsOneWidget);
    expect(m.almacen.datos, isEmpty);
    expect(m.api.llamadas, isEmpty);
  });

  testWidgets('token dentro del margen de 60 s se considera vencido', (t) async {
    final m = await montar(t, apiFeliz('Docente'),
        almacen: almacenConSesion('Docente',
            vence: ahoraFijo.add(const Duration(seconds: 30))));
    expect(k('login'), findsOneWidget);
    expect(m.almacen.datos, isEmpty);
  });

  for (final rol in roles) {
    testWidgets('/me 200 como $rol: llega a su inicio con el token', (t) async {
      final m = await montar(t, apiFeliz(rol), almacen: almacenConSesion(rol));
      expect(k(claveInicio[rol]!), findsOneWidget);
      final me = m.api.a('/api/auth/me').first;
      expect(me.authorization, 'Bearer ${tokenDe(rol)}');
      expect(m.almacen.datos[SesionSegura.kToken], tokenDe(rol));
    });
  }

  testWidgets('/me 200 con rol desconocido: login con aviso y token borrado',
      (t) async {
    final m = await montar(t, apiFeliz('Docente', {
      '/api/auth/me': (o) => resp(200, {...perfil('Docente'), 'rol': 'Root'}),
    }), almacen: almacenConSesion('Docente'));
    expect(k('login'), findsOneWidget);
    expect(find.text(Textos.rolNoValido), findsOneWidget);
    expect(m.almacen.datos, isEmpty);
  });

  testWidgets('/me 401: login con aviso y token borrado', (t) async {
    final m = await montar(t, apiFeliz('Docente', {
      '/api/auth/me': (o) => resp(401, {'detail': 'x'}),
    }), almacen: almacenConSesion('Docente'));
    expect(k('login_aviso_sesion'), findsOneWidget);
    expect(find.text(Textos.sesionFinalizada), findsOneWidget);
    expect(m.almacen.datos, isEmpty);
  });

  final fallos = <String, Manejador>{
    '500': (o) => resp(500, {}),
    '503': (o) => resp(503, {}),
    'error de red': errorDeRed,
  };
  fallos.forEach((nombre, fallo) {
    testWidgets('/me $nombre: Reintentar sin borrar el token y el reintento funciona',
        (t) async {
      var n = 0;
      final m = await montar(t, apiFeliz('Estudiante', {
        '/api/auth/me': (o) => ++n == 1 ? fallo(o) : resp(200, perfil('Estudiante')),
      }), almacen: almacenConSesion('Estudiante'));
      expect(k('splash_error'), findsOneWidget);
      expect(k('boton_reintentar'), findsOneWidget);
      expect(find.text(nombre == 'error de red' ? Textos.errorRed : Textos.errorServidor),
          findsOneWidget);
      expect(m.almacen.datos[SesionSegura.kToken], tokenDe('Estudiante'));

      await t.tap(k('boton_reintentar'));
      await t.pumpAndSettle();
      expect(k('inicio_estudiante'), findsOneWidget);
      expect(n, 2);
    });
  });
}
