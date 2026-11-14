import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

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
        GoRoute(
          path: Rutas.admin,
          builder: (context, state) => const InicioAdministrador(),
        ),
        GoRoute(
          path: Rutas.adminCanvas,
          builder: (context, state) => const CanvasAdminScreen(),
        ),
        GoRoute(
          path: Rutas.adminPerfil,
          builder: (context, state) => const PerfilScreen(),
        ),
      ]),
      _shell(SeccionesRol.docente, [
        GoRoute(
          path: Rutas.docente,
          builder: (context, state) => const InicioDocente(),
        ),
        GoRoute(
          path: Rutas.docenteAsignaturas,
          builder: (context, state) => const MisAsignaturasDocente(),
        ),
        GoRoute(
          path: Rutas.docentePerfil,
          builder: (context, state) => const PerfilScreen(),
        ),
      ]),
      _shell(SeccionesRol.estudiante, [
        GoRoute(
          path: Rutas.estudiante,
          builder: (context, state) => const InicioEstudiante(),
        ),
        GoRoute(
          path: Rutas.estudianteAsignaturas,
          builder: (context, state) => const MisMatriculasEstudiante(),
        ),
        GoRoute(
          path: Rutas.estudiantePerfil,
          builder: (context, state) => const PerfilScreen(),
        ),
      ]),
    ],
  );
  ref.onDispose(() {
    router.dispose();
    refresco.dispose();
  });
  return router;
});

StatefulShellRoute _shell(SeccionesRol secciones, List<GoRoute> rutas) =>
    StatefulShellRoute.indexedStack(
      builder: (context, state, shell) =>
          ShellRol(secciones: secciones, navigationShell: shell),
      branches: [
        for (final r in rutas) StatefulShellBranch(routes: [r]),
      ],
    );
