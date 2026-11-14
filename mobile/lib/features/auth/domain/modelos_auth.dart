import '../../../core/network/auth_interceptor.dart';

/// Roles del contrato (valores exactos, sensibles a mayúsculas).
enum Rol {
  administrador('Administrador'),
  docente('Docente'),
  estudiante('Estudiante');

  const Rol(this.valorApi);
  final String valorApi;

  static Rol? fromApi(Object? v) {
    for (final r in Rol.values) {
      if (r.valorApi == v) return r;
    }
    return null;
  }
}

DateTime _utc(String s) => DateTime.parse(s).toUtc();
DateTime? _utcOrNull(Object? s) => s is String ? _utc(s) : null;

class LoginRequest {
  const LoginRequest({required this.email, required this.password});
  final String email;
  final String password;

  Map<String, dynamic> toJson() => {
    'email': email.trim(),
    'password': password,
  };

  @override
  String toString() => 'LoginRequest(email: ***, password: ***)';
}

class UsuarioActual {
  const UsuarioActual({
    required this.id,
    required this.email,
    required this.nombreCompleto,
    required this.rol,
  });

  final int id;
  final String email;
  final String nombreCompleto;

  /// `null` = valor no reconocido.
  final Rol? rol;

  factory UsuarioActual.fromJson(Map<String, dynamic> j) => UsuarioActual(
    id: (j['id'] as num).toInt(),
    email: j['email'] as String,
    nombreCompleto: j['nombreCompleto'] as String,
    rol: Rol.fromApi(j['rol']),
  );

  Map<String, dynamic> toJson() => {
    'id': id,
    'email': email,
    'nombreCompleto': nombreCompleto,
    'rol': rol?.valorApi,
  };

  @override
  String toString() => 'UsuarioActual(id: $id, rol: ${rol?.valorApi})';
}

class LoginResponse {
  const LoginResponse({
    required this.accessToken,
    required this.tokenType,
    required this.expiresAtUtc,
    required this.expiresInSeconds,
    required this.user,
  });

  final String accessToken;
  final String tokenType;
  final DateTime expiresAtUtc;
  final int expiresInSeconds;
  final UsuarioActual user;

  factory LoginResponse.fromJson(Map<String, dynamic> j) => LoginResponse(
    accessToken: j['accessToken'] as String,
    tokenType: (j['tokenType'] as String?) ?? 'Bearer',
    expiresAtUtc: _utc(j['expiresAtUtc'] as String),
    expiresInSeconds: (j['expiresInSeconds'] as num).toInt(),
    user: UsuarioActual.fromJson(j['user'] as Map<String, dynamic>),
  );

  /// La menor entre la expiración del servidor y la calculada con el reloj local.
  DateTime expiracionEfectiva(DateTime recibidoUtc) {
    final local = recibidoUtc.add(Duration(seconds: expiresInSeconds));
    return local.isBefore(expiresAtUtc) ? local : expiresAtUtc;
  }

  @override
  String toString() =>
      'LoginResponse(user: ${user.id}, expiresAtUtc: $expiresAtUtc)';
}

class DocentePerfil {
  const DocentePerfil({
    required this.id,
    required this.codigoEmpleado,
    required this.departamento,
  });
  final int id;
  final String codigoEmpleado;
  final String? departamento;

  factory DocentePerfil.fromJson(Map<String, dynamic> j) => DocentePerfil(
    id: (j['id'] as num).toInt(),
    codigoEmpleado: j['codigoEmpleado'] as String,
    departamento: j['departamento'] as String?,
  );
}

class EstudiantePerfil {
  const EstudiantePerfil({
    required this.id,
    required this.numeroCuenta,
    required this.emailInstitucional,
  });
  final int id;
  final String numeroCuenta;
  final String emailInstitucional;

  factory EstudiantePerfil.fromJson(Map<String, dynamic> j) => EstudiantePerfil(
    id: (j['id'] as num).toInt(),
    numeroCuenta: j['numeroCuenta'] as String,
    emailInstitucional: j['emailInstitucional'] as String,
  );
}

class PerfilResponse {
  const PerfilResponse({
    required this.id,
    required this.email,
    required this.nombreCompleto,
    required this.rol,
    required this.activo,
    required this.ultimoAccesoUtc,
    required this.docente,
    required this.estudiante,
  });

  final int id;
  final String email;
  final String nombreCompleto;
  final Rol? rol;
  final bool activo;
  final DateTime? ultimoAccesoUtc;
  final DocentePerfil? docente;
  final EstudiantePerfil? estudiante;

  factory PerfilResponse.fromJson(Map<String, dynamic> j) => PerfilResponse(
    id: (j['id'] as num).toInt(),
    email: j['email'] as String,
    nombreCompleto: j['nombreCompleto'] as String,
    rol: Rol.fromApi(j['rol']),
    activo: (j['activo'] as bool?) ?? true,
    ultimoAccesoUtc: _utcOrNull(j['ultimoAccesoUtc']),
    docente: j['docente'] is Map<String, dynamic>
        ? DocentePerfil.fromJson(j['docente'] as Map<String, dynamic>)
        : null,
    estudiante: j['estudiante'] is Map<String, dynamic>
        ? EstudiantePerfil.fromJson(j['estudiante'] as Map<String, dynamic>)
        : null,
  );

  UsuarioActual get usuario => UsuarioActual(
    id: id,
    email: email,
    nombreCompleto: nombreCompleto,
    rol: rol,
  );
}

/// Sesión persistida. `expiresAtUtc` ya es la expiración efectiva.
class SesionGuardada implements SesionParaInterceptor {
  const SesionGuardada({
    required this.accessToken,
    required this.expiresAtUtc,
    required this.user,
  });

  @override
  final String accessToken;
  final DateTime expiresAtUtc;
  final UsuarioActual user;

  @override
  bool vencida(DateTime ahoraUtc, {Duration margen = Duration.zero}) =>
      !ahoraUtc.isBefore(expiresAtUtc.subtract(margen));

  SesionGuardada conUsuario(UsuarioActual u) => SesionGuardada(
    accessToken: accessToken,
    expiresAtUtc: expiresAtUtc,
    user: u,
  );

  @override
  String toString() =>
      'SesionGuardada(user: ${user.id}, expiresAtUtc: $expiresAtUtc)';
}

/// Resultado de una llamada de cierre en el servidor. Nunca contiene el token.
enum CierreRemoto { confirmado, tokenYaInvalido, sinConfirmar }
