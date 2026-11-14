import 'package:dio/dio.dart';

import 'error_app.dart';

/// Marca en `extra` para que el interceptor no agregue el token ni cierre la
/// sesión por un 401 (login, logout, logout-all y la verificación del splash).
const kSkipAuth = 'aulacheck.skipAuth';
const _kTokenUsado = 'aulacheck.tokenUsado';
const rutaLogin = '/api/auth/login';

/// Datos mínimos de la sesión que necesita el interceptor.
abstract interface class SesionParaInterceptor {
  String get accessToken;
  bool vencida(DateTime ahoraUtc, {Duration margen});
}

/// Agrega `Authorization: Bearer` y convierte un 401 de una ruta protegida en
/// un cierre de sesión global. Nunca registra el token ni cuerpos.
class AuthInterceptor extends Interceptor {
  AuthInterceptor({
    required this.leerSesion,
    required this.cancelTokenSesion,
    required this.alRecibir401,
    required this.alExpirarLocal,
    required this.ahoraUtc,
    this.margen = const Duration(seconds: 60),
  });

  final SesionParaInterceptor? Function() leerSesion;
  final CancelToken Function() cancelTokenSesion;
  final Future<void> Function(String tokenUsado) alRecibir401;
  final Future<void> Function() alExpirarLocal;
  final DateTime Function() ahoraUtc;
  final Duration margen;

  static bool esLogin(RequestOptions o) => o.path.endsWith(rutaLogin);
  bool _omitir(RequestOptions o) => esLogin(o) || o.extra[kSkipAuth] == true;

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    if (_omitir(options)) return handler.next(options);

    final sesion = leerSesion();
    if (sesion == null) return handler.next(options);

    if (sesion.vencida(ahoraUtc(), margen: margen)) {
      await alExpirarLocal();
      return handler.reject(
        DioException(
          requestOptions: options,
          type: DioExceptionType.cancel,
          error: const ErrorSesionExpirada(),
        ),
      );
    }
    options.headers['Authorization'] = 'Bearer ${sesion.accessToken}';
    options.extra[_kTokenUsado] = sesion.accessToken;
    options.cancelToken ??= cancelTokenSesion();
    handler.next(options);
  }

  @override
  Future<void> onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final o = err.requestOptions;
    if (err.response?.statusCode == 401 && !_omitir(o)) {
      final usado = o.extra[_kTokenUsado] as String?;
      if (usado != null) await alRecibir401(usado);
      return handler.next(err.copyWith(error: const ErrorSesionFinalizada()));
    }
    handler.next(err);
  }
}
