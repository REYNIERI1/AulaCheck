import '../../features/auth/domain/modelos_auth.dart';
import '../../features/auth/presentation/sesion_controller.dart';

/// Rutas de la app.
abstract final class Rutas {
  static const splash = '/splash';
  static const login = '/login';

  static const admin = '/admin';
  static const adminAsignaturas = '/admin/asignaturas';
  static const adminCanvas = '/admin/canvas';
  static const adminPerfil = '/admin/perfil';

  static const docente = '/docente';
  static const docenteAsignaturas = '/docente/asignaturas';
  static const docentePerfil = '/docente/perfil';

  static const estudiante = '/estudiante';
  static const estudianteAsistencia = '/estudiante/asistencia';
  static const estudianteAsignaturas = '/estudiante/asignaturas';

  /// Detalle de asistencia del Estudiante en una asignatura (Fase 12).
  static String estudianteAsignatura(int id) => '/estudiante/asignatura/$id';
  static const estudiantePerfil = '/estudiante/perfil';
}

/// Inicio de cada rol. Un rol desconocido nunca llega aquí: la sesión se cierra.
String rutaInicio(Rol rol) => switch (rol) {
  Rol.administrador => Rutas.admin,
  Rol.docente => Rutas.docente,
  Rol.estudiante => Rutas.estudiante,
};

bool _bajo(String location, String prefijo) =>
    location == prefijo || location.startsWith('$prefijo/');

/// Regla de redirección (función pura, fácil de probar).
String? redirigirPorSesion(EstadoSesion estado, String location) {
  switch (estado) {
    case SesionCargando():
    case SesionErrorVerificacion():
      return location == Rutas.splash ? null : Rutas.splash;
    case SesionNoAutenticada():
      return location == Rutas.login ? null : Rutas.login;
    case SesionAutenticada(:final sesion):
      final rol = sesion.user.rol;
      if (rol == null) return location == Rutas.login ? null : Rutas.login;
      final inicio = rutaInicio(rol);
      return _bajo(location, inicio) ? null : inicio;
  }
}
