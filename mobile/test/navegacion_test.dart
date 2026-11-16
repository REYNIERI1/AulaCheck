// QA Fase 10 - Navegacion: tabla de redirigirPorSesion y barra inferior por rol.
import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/config/textos_docente.dart';
import 'package:aulacheck/core/network/error_app.dart';
import 'package:aulacheck/core/router/rutas.dart';
import 'package:aulacheck/features/auth/domain/modelos_auth.dart';
import 'package:aulacheck/features/auth/presentation/sesion_controller.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

SesionAutenticada autenticada(Rol? rol) => SesionAutenticada(SesionGuardada(
      accessToken: 't',
      expiresAtUtc: ahoraFijo,
      user: UsuarioActual(id: 1, email: 'a@b.c', nombreCompleto: 'A', rol: rol),
    ));

const rutasApp = [
  Rutas.splash, Rutas.login,
  Rutas.admin, Rutas.adminCanvas, Rutas.adminPerfil,
  Rutas.docente, Rutas.docenteAsignaturas, Rutas.docentePerfil,
  Rutas.estudiante, Rutas.estudianteAsignaturas, Rutas.estudiantePerfil,
  '/', '/desconocida', '/administrador', '/docentes', '/estudiante-x',
];

void main() {
  group('redirigirPorSesion (tabla completa)', () {
    final noAuth = <String, EstadoSesion>{
      'cargando': const SesionCargando(),
      'error de verificacion': const SesionErrorVerificacion(ErrorRed()),
    };
    noAuth.forEach((nombre, estado) {
      for (final r in rutasApp) {
        test('$nombre en $r -> splash', () {
          expect(redirigirPorSesion(estado, r), r == Rutas.splash ? isNull : Rutas.splash);
        });
      }
    });

    for (final estado in [const SesionNoAutenticada(),
                          const SesionNoAutenticada(motivo: 'x')]) {
      for (final r in rutasApp) {
        test('sin sesion (motivo=${estado.motivo}) en $r -> login', () {
          expect(redirigirPorSesion(estado, r), r == Rutas.login ? isNull : Rutas.login);
        });
      }
    }

    const propias = {
      Rol.administrador: [Rutas.admin, Rutas.adminCanvas, Rutas.adminPerfil],
      Rol.docente: [Rutas.docente, Rutas.docenteAsignaturas, Rutas.docentePerfil],
      Rol.estudiante: [
        Rutas.estudiante, Rutas.estudianteAsignaturas, Rutas.estudiantePerfil
      ],
    };
    for (final rol in Rol.values) {
      for (final r in rutasApp) {
        final permitida = propias[rol]!.contains(r);
        test('${rol.valorApi} en $r -> ${permitida ? 'se queda' : rutaInicio(rol)}', () {
          expect(redirigirPorSesion(autenticada(rol), r),
              permitida ? isNull : rutaInicio(rol));
        });
      }
    }

    for (final r in rutasApp) {
      test('rol desconocido en $r -> login', () {
        expect(redirigirPorSesion(autenticada(null), r),
            r == Rutas.login ? isNull : Rutas.login);
      });
    }
  });

  group('barra inferior por rol', () {
    const esperado = {
      'Administrador': (Textos.navCanvas, 'canvas_admin'),
      'Docente': (Textos.navAsignaturas, 'mis_asignaturas_docente'),
      'Estudiante': (Textos.navAsignaturas, 'mis_matriculas_estudiante'),
    };
    for (final rol in roles) {
      // Fase 12: el Estudiante tiene 4 destinos (Inicio, Asistencia, Asignaturas, Perfil).
      final est = rol == 'Estudiante';
      final etiquetas = [
        Textos.navInicio,
        if (est) TR.navAsistencia,
        esperado[rol]!.$1,
        Textos.navPerfil,
      ];
      testWidgets('$rol: ${etiquetas.join(', ')} y navegacion', (t) async {
        await montar(t, apiFeliz(rol), almacen: almacenConSesion(rol));
        final barra = k('barra_navegacion');
        expect(barra, findsOneWidget);
        expect(t.widget<NavigationBar>(barra).destinations, hasLength(etiquetas.length));
        for (final etiqueta in etiquetas) {
          expect(find.descendant(of: barra, matching: find.text(etiqueta)), findsOneWidget);
        }
        expect(k('nav_asistencia'), est ? findsOneWidget : findsNothing);
        if (est) {
          await tocar(t, 'nav_asistencia');
          expect(k('mi_asistencia'), findsOneWidget);
          expect(t.widget<NavigationBar>(barra).selectedIndex, 1);
        }
        await tocar(t, 'nav_seccion');
        expect(k(esperado[rol]!.$2), findsOneWidget);
        expect(t.widget<NavigationBar>(barra).selectedIndex, est ? 2 : 1);
        await tocar(t, 'nav_perfil');
        expect(k('perfil'), findsOneWidget);
        await tocar(t, 'nav_inicio');
        expect(k(claveInicio[rol]!), findsOneWidget);
      });
    }

    testWidgets('login y splash no muestran la barra', (t) async {
      await montar(t, apiFeliz('Docente'));
      expect(k('barra_navegacion'), findsNothing);
    });
  });
}
