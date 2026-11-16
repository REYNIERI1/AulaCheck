import '../config/textos.dart';

/// Error tipado de la app, con un mensaje en español listo para mostrar.
/// Nunca contiene tokens, contraseñas ni cuerpos de petición.
sealed class ErrorApp implements Exception {
  const ErrorApp(this.mensaje);
  final String mensaje;

  /// Si es `false`, la UI no muestra nada (p. ej. petición cancelada al cerrar sesión).
  bool get visible => true;

  @override
  String toString() => '$runtimeType';
}

/// 400. `campos` con claves normalizadas a minúsculas.
class ErrorValidacion extends ErrorApp {
  const ErrorValidacion(super.mensaje, this.campos);
  final Map<String, List<String>> campos;
}

/// 401 en `/api/auth/login`.
class ErrorCredenciales extends ErrorApp {
  const ErrorCredenciales() : super(Textos.credencialesIncorrectas);
}

/// 423 (cuenta bloqueada): mensaje del servidor.
class ErrorCuentaBloqueada extends ErrorApp {
  const ErrorCuentaBloqueada(super.mensaje);
}

/// 401 fuera del login: la sesión ya no es válida.
class ErrorSesionFinalizada extends ErrorApp {
  const ErrorSesionFinalizada() : super(Textos.sesionFinalizada);
}

/// Expiración local antes de enviar la petición.
class ErrorSesionExpirada extends ErrorApp {
  const ErrorSesionExpirada() : super(Textos.sesionExpirada);
  @override
  bool get visible => false;
}

/// Rol no reconocido por la app.
class ErrorRolNoValido extends ErrorApp {
  const ErrorRolNoValido() : super(Textos.rolNoValido);
}

class ErrorSinPermiso extends ErrorApp {
  const ErrorSinPermiso() : super(Textos.sinPermiso);
}

class ErrorNoEncontrado extends ErrorApp {
  const ErrorNoEncontrado() : super(Textos.noEncontrado);
}

/// 409 / 422 (y otros con `codigo`). El mensaje sale del mapeo por `codigo`
/// o, si no hay mapeo, del `detail` del servidor.
class ErrorReglaNegocio extends ErrorApp {
  const ErrorReglaNegocio(
    super.mensaje, {
    this.codigo,
    this.detalle,
    this.estadoActual,
    this.disponibleDesdeUtc,
  });

  /// Extensión `codigo` de ProblemDetails (p. ej. `CONFLICTO_HORARIO`).
  final String? codigo;

  /// `detail` original del servidor.
  final String? detalle;

  /// Extensión `estadoActual` (conflictos de estado).
  final String? estadoActual;

  /// Extensión `disponibleDesdeUtc` (`MARGEN_EVENTOS_PENDIENTE`).
  final DateTime? disponibleDesdeUtc;
}

/// 429. `reintentarEn` viene de `Retry-After`.
class ErrorDemasiadasSolicitudes extends ErrorApp {
  const ErrorDemasiadasSolicitudes(super.mensaje, this.reintentarEn);
  final Duration? reintentarEn;
}

class ErrorServidor extends ErrorApp {
  const ErrorServidor() : super(Textos.errorServidor);
}

class ErrorTiempoAgotado extends ErrorApp {
  const ErrorTiempoAgotado() : super(Textos.errorTiempo);
}

class ErrorRed extends ErrorApp {
  const ErrorRed() : super(Textos.errorRed);
}

class ErrorInesperado extends ErrorApp {
  const ErrorInesperado() : super(Textos.errorInesperado);
}

/// Petición cancelada (cierre de sesión): silenciosa.
class ErrorCancelado extends ErrorApp {
  const ErrorCancelado() : super('');
  @override
  bool get visible => false;
}

/// Logout-all sin confirmación del servidor: la sesión local se conserva.
class ErrorCerrarTodas extends ErrorApp {
  const ErrorCerrarTodas() : super(Textos.errorCerrarTodas);
}
