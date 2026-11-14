// QA Fase 10 - 401 global, perfil, logout y logout-all.
import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/storage/sesion_segura.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

const rutasInicio = {
  'Administrador': '/api/asignaturas',
  'Docente': '/api/docentes/me/asignaturas',
  'Estudiante': '/api/estudiantes/me/resumen-asistencia',
};

Future<Montaje> alPerfil(WidgetTester t, String rol,
    [Map<String, Manejador> extra = const {}]) async {
  final m = await montar(t, apiFeliz(rol, extra), almacen: almacenConSesion(rol));
  await tocar(t, 'nav_perfil');
  return m;
}

void main() {
  group('401 global', () {
    for (final rol in roles) {
      testWidgets('GET de inicio con 401 ($rol): cierre de sesion con aviso',
          (t) async {
        final m = await montar(t, apiFeliz(rol, {
          rutasInicio[rol]!: (o) => resp(401, {'detail': 'x'}),
        }), almacen: almacenConSesion(rol));
        expect(k('login'), findsOneWidget);
        expect(k('login_aviso_sesion'), findsOneWidget);
        expect(find.text(Textos.sesionFinalizada), findsOneWidget);
        expect(m.almacen.datos, isEmpty);
      });
    }

    testWidgets('500 en un GET de inicio NO cierra la sesion', (t) async {
      final m = await montar(t, apiFeliz('Docente', {
        '/api/docentes/me/asignaturas': (o) => resp(500, {}),
      }), almacen: almacenConSesion('Docente'));
      expect(k('estado_error'), findsOneWidget);
      expect(m.almacen.datos[SesionSegura.kToken], tokenDe('Docente'));
    });

    testWidgets('token vencido localmente durante el uso: cierra con aviso de expiracion',
        (t) async {
      final m = await montar(t, apiFeliz('Docente'), almacen: almacenConSesion('Docente'));
      m.reloj.ahora = ahoraFijo.add(const Duration(hours: 2));
      await tocar(t, 'nav_perfil');
      expect(k('login'), findsOneWidget);
      expect(find.text(Textos.sesionExpirada), findsOneWidget);
      expect(m.almacen.datos, isEmpty);
    });
  });

  group('perfil', () {
    testWidgets('Docente: datos de /me (codigo, departamento, ultimo acceso)', (t) async {
      final m = await alPerfil(t, 'Docente');
      expect(find.text('Ana Demo'), findsWidgets);
      expect(find.text('demo@uth.test'), findsOneWidget);
      expect(find.text('Docente'), findsOneWidget);
      expect(find.text('EMP-007'), findsOneWidget);
      expect(find.text('Informatica'), findsOneWidget);
      expect(k('perfil_ultimo_acceso'), findsOneWidget);
      expect(k('perfil_numero_cuenta'), findsNothing);
      expect(m.api.a('/api/auth/me').last.authorization, 'Bearer ${tokenDe('Docente')}');
    });

    testWidgets('Estudiante: numero de cuenta y sin datos de docente', (t) async {
      await alPerfil(t, 'Estudiante');
      expect(find.text('20261001'), findsOneWidget);
      expect(k('perfil_codigo_empleado'), findsNothing);
    });

    testWidgets('Administrador: solo datos basicos', (t) async {
      await alPerfil(t, 'Administrador');
      expect(k('perfil_rol'), findsOneWidget);
      expect(k('perfil_codigo_empleado'), findsNothing);
      expect(k('perfil_numero_cuenta'), findsNothing);
    });

    testWidgets('error al cargar el perfil y Reintentar', (t) async {
      var n = 0;
      await montar(t, apiFeliz('Docente', {
        // 1ra /me = splash; 2da = perfil (falla); 3ra = reintento.
        '/api/auth/me': (o) => ++n == 2 ? resp(503, {}) : resp(200, perfil('Docente')),
      }), almacen: almacenConSesion('Docente'));
      await tocar(t, 'nav_perfil');
      expect(k('estado_error'), findsOneWidget);
      await tocar(t, 'boton_reintentar');
      expect(k('perfil_nombre'), findsOneWidget);
    });
  });

  group('logout', () {
    testWidgets('POST /logout con el token y borrado local', (t) async {
      final m = await alPerfil(t, 'Docente');
      await tocar(t, 'perfil_cerrar_sesion');
      expect(k('login'), findsOneWidget);
      expect(k('login_aviso_sesion'), findsNothing);
      expect(m.almacen.datos, isEmpty);
      final l = m.api.a('/api/auth/logout').single;
      expect(l.metodo, 'POST');
      expect(l.authorization, 'Bearer ${tokenDe('Docente')}');
    });

    for (final (nombre, fallo) in <(String, Manejador)>[
      ('error de red', errorDeRed),
      ('500', (o) => resp(500, {})),
    ]) {
      testWidgets('POST /logout con $nombre: igual cierra la sesion local', (t) async {
        final m = await alPerfil(t, 'Estudiante', {'/api/auth/logout': fallo});
        await tocar(t, 'perfil_cerrar_sesion');
        expect(k('login'), findsOneWidget);
        expect(m.almacen.datos, isEmpty);
      });
    }

    testWidgets('despues del logout, un nuevo login de otro rol va a su inicio',
        (t) async {
      final m = await alPerfil(t, 'Docente');
      await tocar(t, 'perfil_cerrar_sesion');
      m.api.manejador = apiFeliz('Estudiante');
      await enviarLogin(t);
      expect(k('inicio_estudiante'), findsOneWidget);
      expect(find.text('EMP-007'), findsNothing);
    });
  });

  group('logout-all', () {
    testWidgets('cancelar: no llama al servidor y conserva la sesion', (t) async {
      final m = await alPerfil(t, 'Docente');
      await tocar(t, 'perfil_cerrar_todas');
      expect(k('dialogo_cerrar_todas'), findsOneWidget);
      await tocar(t, 'dialogo_cancelar');
      expect(k('dialogo_cerrar_todas'), findsNothing);
      expect(k('perfil'), findsOneWidget);
      expect(m.api.a('/api/auth/logout-all'), isEmpty);
      expect(m.almacen.datos[SesionSegura.kToken], tokenDe('Docente'));
    });

    testWidgets('confirmar: POST con token, borrado local y aviso', (t) async {
      final m = await alPerfil(t, 'Docente');
      await tocar(t, 'perfil_cerrar_todas');
      await tocar(t, 'dialogo_confirmar');
      expect(k('login'), findsOneWidget);
      expect(find.text(Textos.sesionCerradaTodas), findsOneWidget);
      expect(m.almacen.datos, isEmpty);
      final l = m.api.a('/api/auth/logout-all').single;
      expect(l.authorization, 'Bearer ${tokenDe('Docente')}');
    });

    testWidgets('confirmar con error de red: avisa y conserva la sesion', (t) async {
      final m = await alPerfil(t, 'Docente', {'/api/auth/logout-all': errorDeRed});
      await tocar(t, 'perfil_cerrar_todas');
      await tocar(t, 'dialogo_confirmar');
      expect(find.text(Textos.errorCerrarTodas), findsOneWidget);
      expect(k('perfil'), findsOneWidget);
      expect(m.almacen.datos[SesionSegura.kToken], tokenDe('Docente'));
    });

    testWidgets('confirmar con 401: cierra con aviso de sesion finalizada', (t) async {
      final m = await alPerfil(t, 'Docente',
          {'/api/auth/logout-all': (o) => resp(401, {'detail': 'x'})});
      await tocar(t, 'perfil_cerrar_todas');
      await tocar(t, 'dialogo_confirmar');
      expect(k('login'), findsOneWidget);
      expect(find.text(Textos.sesionFinalizada), findsOneWidget);
      expect(m.almacen.datos, isEmpty);
    });
  });
}
