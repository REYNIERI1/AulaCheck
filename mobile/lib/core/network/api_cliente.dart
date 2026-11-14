import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/auth/presentation/sesion_controller.dart';
import '../config/entorno.dart';
import '../time/reloj.dart';
import 'auth_interceptor.dart';

/// Adaptador HTTP opcional. QA puede sustituirlo por uno falso para probar sin
/// red conservando el [AuthInterceptor].
final httpClientAdapterProvider = Provider<HttpClientAdapter?>((ref) => null);

/// Cliente HTTP de la app. Sin interceptor de logs: nunca se registran
/// cabeceras, tokens ni cuerpos.
final dioProvider = Provider<Dio>((ref) {
  final entorno = ref.watch(entornoProvider);
  final reloj = ref.watch(relojProvider);
  final dio = Dio(
    BaseOptions(
      baseUrl: entorno.apiBaseUrl,
      connectTimeout: const Duration(seconds: 10),
      receiveTimeout: const Duration(seconds: 15),
      sendTimeout: const Duration(seconds: 10),
      headers: {'Accept': 'application/json'},
      contentType: Headers.jsonContentType,
    ),
  );
  final adaptador = ref.watch(httpClientAdapterProvider);
  if (adaptador != null) dio.httpClientAdapter = adaptador;

  // Lecturas perezosas: evitan el ciclo Dio -> sesión -> repositorio -> Dio.
  SesionController ctrl() => ref.read(sesionControllerProvider.notifier);
  dio.interceptors.add(
    AuthInterceptor(
      leerSesion: () => ctrl().actual,
      cancelTokenSesion: () => ctrl().cancelToken,
      alRecibir401: (token) => ctrl().alRecibir401(token),
      alExpirarLocal: () => ctrl().expirarLocal(),
      ahoraUtc: reloj.ahoraUtc,
      margen: SesionController.margen,
    ),
  );
  return dio;
});
