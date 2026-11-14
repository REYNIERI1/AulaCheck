import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_cliente.dart';
import '../../../core/network/auth_interceptor.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../domain/modelos_auth.dart';

abstract interface class AuthRepository {
  /// 200 -> [LoginResponse]. Lanza [ErrorApp] (credenciales, validación, 429, red...).
  Future<LoginResponse> login(LoginRequest request);

  /// `GET /api/auth/me`. Con [token] explícito no pasa por el cierre global de
  /// sesión: un 401 se devuelve como [ErrorSesionFinalizada].
  Future<PerfilResponse> me({String? token});

  /// `POST /api/auth/logout`. No lanza.
  Future<CierreRemoto> logout(String accessToken);

  /// `POST /api/auth/logout-all`. No lanza.
  Future<CierreRemoto> logoutAll(String accessToken);
}

class ApiAuthRepository implements AuthRepository {
  ApiAuthRepository(this._dio);
  final Dio _dio;

  static const _timeoutCierre = Duration(seconds: 5);

  Options _conToken(String token, {Duration? timeout}) => Options(
    headers: {'Authorization': 'Bearer $token'},
    extra: {kSkipAuth: true},
    sendTimeout: timeout,
    receiveTimeout: timeout,
  );

  @override
  Future<LoginResponse> login(LoginRequest request) async {
    try {
      final r = await _dio.post<Map<String, dynamic>>(
        rutaLogin,
        data: request.toJson(),
      );
      return LoginResponse.fromJson(r.data!);
    } on DioException catch (e) {
      throw mapearDioError(e, esLogin: true);
    } on TypeError {
      throw const ErrorInesperado();
    }
  }

  @override
  Future<PerfilResponse> me({String? token}) async {
    try {
      final r = await _dio.get<Map<String, dynamic>>(
        '/api/auth/me',
        options: token == null ? null : _conToken(token),
      );
      return PerfilResponse.fromJson(r.data!);
    } on DioException catch (e) {
      throw mapearDioError(e);
    } on TypeError {
      throw const ErrorInesperado();
    }
  }

  Future<CierreRemoto> _cerrarEnServidor(String path, String token) async {
    try {
      await _dio
          .post<void>(path, options: _conToken(token, timeout: _timeoutCierre))
          .timeout(_timeoutCierre);
      return CierreRemoto.confirmado;
    } on DioException catch (e) {
      return e.response?.statusCode == 401
          ? CierreRemoto.tokenYaInvalido
          : CierreRemoto.sinConfirmar;
    } catch (_) {
      return CierreRemoto.sinConfirmar;
    }
  }

  @override
  Future<CierreRemoto> logout(String accessToken) =>
      _cerrarEnServidor('/api/auth/logout', accessToken);

  @override
  Future<CierreRemoto> logoutAll(String accessToken) =>
      _cerrarEnServidor('/api/auth/logout-all', accessToken);
}

final authRepositoryProvider = Provider<AuthRepository>(
  (ref) => ApiAuthRepository(ref.watch(dioProvider)),
);
