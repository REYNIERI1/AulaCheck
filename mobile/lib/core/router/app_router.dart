import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../features/asistencia/presentation/asistencia_screen.dart';
import '../../features/auth/presentation/login_screen.dart';
import '../../features/auth/presentation/sesion_controller.dart';
import '../../features/auth/presentation/splash_screen.dart';
import '../../features/inicio/presentation/canvas_admin_screen.dart';
import '../../features/inicio/presentation/inicio_administrador.dart';
import '../../features/inicio/presentation/inicio_docente.dart';
import '../../features/inicio/presentation/inicio_estudiante.dart';
import '../../features/inicio/presentation/mis_asignaturas_docente.dart';
import '../../features/inicio/presentation/mis_matriculas_estudiante.dart';
import '../../features/inicio/presentation/perfil_screen.dart';
import '../../features/inicio/presentation/shell_rol.dart';
import '../../features/reportes/presentation/historial_estudiante_screen.dart';
import '../../features/reportes/presentation/mi_asistencia.dart';
import '../../features/sesiones/presentation/asignaturas_screen.dart';
import '../../features/sesiones/presentation/detalle_asignatura_screen.dart';
import '../../features/sesiones/presentation/detalle_sesion_screen.dart';
import 'rutas.dart';

/// Router con redirección por sesión y rol. Reacciona a login, logout,
/// logout-all, expiración y 401 mediante `refreshListenable`.
final routerProvider = Provider<GoRouter>((ref) {
  final refresco = ValueNotifier<EstadoSesion>(
    ref.read(sesionControllerProvider),
  );
  ref.listen<EstadoSesion>(
    sesionControllerProvider,
    (_, s) => refresco.value = s,
  );

  final router = GoRouter(
    initialLocation: Rutas.splash,
    refreshListenable: refresco,
    redirect: (context, state) =>
        redirigirPorSesion(ref.read(sesionControllerProvider), state.uri.path),
    routes: [
      GoRoute(
        path: Rutas.splash,
        builder: (context, state) => const SplashScreen(),
      ),
      GoRoute(
        path: Rutas.login,
        builder: (context, state) => const LoginScreen(),
      ),
      _shell(SeccionesRol.administrador, [
        [
          GoRoute(
            path: Rutas.admin,
            builder: (context, state) => const InicioAdministrador(),
          ),
          GoRoute(
            path: Rutas.adminAsignaturas,
            builder: (context, state) => const AsignaturasScreen(),
            routes: [_rutaAsignatura()],
          ),
          _rutaSesion(Rutas.admin),
        ],
        [
          GoRoute(
            path: Rutas.adminCanvas,
            builder: (context, state) => const CanvasAdminScreen(),
          ),
        ],
        [
          GoRoute(
            path: Rutas.adminPerfil,
            builder: (context, state) => const PerfilScreen(),
          ),
        ],
      ]),
      _shell(SeccionesRol.docente, [
        [
          GoRoute(
            path: Rutas.docente,
            builder: (context, state) => const InicioDocente(),
          ),
        ],
        [
          GoRoute(
            path: Rutas.docenteAsignaturas,
            builder: (context, state) => const MisAsignaturasDocente(),
            routes: [_rutaAsignatura()],
          ),
          _rutaSesion(Rutas.docente),
        ],
        [
          GoRoute(
            path: Rutas.docentePerfil,
            builder: (context, state) => const PerfilScreen(),
          ),
        ],
      ]),
      _shell(SeccionesRol.estudiante, [
        [
          GoRoute(
            path: Rutas.estudiante,
            builder: (context, state) => const InicioEstudiante(),
          ),
          GoRoute(
            path: '/estudiante/asignatura/:asignaturaId',
            builder: (context, state) => DetalleAsistenciaAsignaturaScreen(
              asignaturaId: _id(state, 'asignaturaId'),
            ),
          ),
        ],
        [
          GoRoute(
            path: Rutas.estudianteAsistencia,
            builder: (context, state) => const MiAsistenciaScreen(),
          ),
        ],
        [
          GoRoute(
            path: Rutas.estudianteAsignaturas,
            builder: (context, state) => const MisMatriculasEstudiante(),
          ),
        ],
        [
          GoRoute(
            path: Rutas.estudiantePerfil,
            builder: (context, state) => const PerfilScreen(),
          ),
        ],
      ]),
    ],
  );
  ref.onDispose(() {
    router.dispose();
    refresco.dispose();
  });
  return router;
});

StatefulShellRoute _shell(
  SeccionesRol secciones,
  List<List<RouteBase>> ramas,
) => StatefulShellRoute.indexedStack(
  builder: (context, state, shell) =>
      ShellRol(secciones: secciones, navigationShell: shell),
  branches: [for (final r in ramas) StatefulShellBranch(routes: r)],
);

int _id(GoRouterState state, String nombre) =>
    int.tryParse(state.pathParameters[nombre] ?? '') ?? 0;

/// `…/asignaturas/:asignaturaId` (hija de la lista de asignaturas del rol).
GoRoute _rutaAsignatura() => GoRoute(
  path: ':asignaturaId',
  builder: (context, state) =>
      DetalleAsignaturaScreen(asignaturaId: _id(state, 'asignaturaId')),
  routes: [
    // Fase 12: historial de un estudiante en la asignatura.
    GoRoute(
      path: 'estudiantes/:estudianteId',
      builder: (context, state) => HistorialEstudianteScreen(
        asignaturaId: _id(state, 'asignaturaId'),
        estudianteId: _id(state, 'estudianteId'),
      ),
    ),
  ],
);

/// `<inicio>/sesiones/:sesionId` y su hija `asistencia`.
GoRoute _rutaSesion(String inicio) => GoRoute(
  path: '$inicio/sesiones/:sesionId',
  builder: (context, state) =>
      DetalleSesionScreen(sesionId: _id(state, 'sesionId')),
  routes: [
    GoRoute(
      path: 'asistencia',
      builder: (context, state) =>
          AsistenciaScreen(sesionId: _id(state, 'sesionId')),
    ),
  ],
);
