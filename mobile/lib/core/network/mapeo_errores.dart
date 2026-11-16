import 'dart:io';

import 'package:dio/dio.dart';

import '../config/textos.dart';
import 'codigos_error.dart';
import 'error_app.dart';

/// `Retry-After`: el contrato usa segundos enteros; por robustez se acepta una fecha HTTP.
Duration? parseRetryAfter(Headers headers, {DateTime? ahoraUtc}) {
  final raw = headers.value('retry-after');
  if (raw == null) return null;
  final secs = int.tryParse(raw.trim());
  if (secs != null) return Duration(seconds: secs < 0 ? 0 : secs);
  try {
    final fecha = HttpDate.parse(raw);
    final d = fecha.difference(ahoraUtc ?? DateTime.now().toUtc());
    return d.isNegative ? Duration.zero : d;
  } catch (_) {
    return null;
  }
}

/// Convierte cualquier error en un [ErrorApp]. `esLogin` cambia el
/// significado de 401 y 429.
ErrorApp mapearError(Object error, {bool esLogin = false}) {
  if (error is ErrorApp) return error;
  if (error is DioException) return mapearDioError(error, esLogin: esLogin);
  if (error is SocketException) return const ErrorRed();
  return const ErrorInesperado();
}

ErrorApp mapearDioError(DioException e, {bool esLogin = false}) {
  final interno = e.error;
  if (interno is ErrorApp) return interno;

  switch (e.type) {
    case DioExceptionType.cancel:
      return const ErrorCancelado();
    case DioExceptionType.connectionTimeout:
    case DioExceptionType.sendTimeout:
    case DioExceptionType.receiveTimeout:
    case DioExceptionType.transformTimeout:
      return const ErrorTiempoAgotado();
    case DioExceptionType.connectionError:
    case DioExceptionType.badCertificate:
      return const ErrorRed();
    case DioExceptionType.unknown:
      return interno is SocketException
          ? const ErrorRed()
          : const ErrorInesperado();
    case DioExceptionType.badResponse:
      break;
  }

  final r = e.response;
  final status = r?.statusCode ?? 0;
  final cuerpo = r?.data is Map ? r!.data as Map : const {};
  final detail = cuerpo['detail'] is String ? cuerpo['detail'] as String : null;

  // Extensiones de ProblemDetails: `codigo`, `estadoActual`, `disponibleDesdeUtc`.
  final codigo = cuerpo['codigo'] is String ? cuerpo['codigo'] as String : null;
  final estadoActual = cuerpo['estadoActual'] is String
      ? cuerpo['estadoActual'] as String
      : null;
  final disponible = cuerpo['disponibleDesdeUtc'] is String
      ? DateTime.tryParse(cuerpo['disponibleDesdeUtc'] as String)?.toUtc()
      : null;

  /// Error de negocio si hay `codigo`: mensaje mapeado o, si no, el `detail`.
  ErrorReglaNegocio? negocio() {
    if (codigo == null) return null;
    final mensaje =
        mensajePorCodigo(
          codigo,
          detail: detail,
          estadoActual: estadoActual,
          disponibleDesdeUtc: disponible,
        ) ??
        detail;
    if (mensaje == null) return null;
    return ErrorReglaNegocio(
      mensaje,
      codigo: codigo,
      detalle: detail,
      estadoActual: estadoActual,
      disponibleDesdeUtc: disponible,
    );
  }

  switch (status) {
    case 400:
      if (cuerpo['errors'] is! Map) {
        final n = negocio();
        if (n != null) return n;
      }
      final campos = <String, List<String>>{};
      final errors = cuerpo['errors'];
      if (errors is Map) {
        errors.forEach((k, v) {
          final lista = v is List ? v.whereType<String>().toList() : <String>[];
          if (lista.isNotEmpty) campos[k.toString().toLowerCase()] = lista;
        });
      }
      return ErrorValidacion(
        campos.isEmpty ? Textos.solicitudInvalida : Textos.revisarDatos,
        campos,
      );
    case 401:
      return esLogin
          ? const ErrorCredenciales()
          : const ErrorSesionFinalizada();
    case 403:
      return const ErrorSinPermiso();
    case 404:
      return negocio() ?? const ErrorNoEncontrado();
    case 409:
    case 422:
      return negocio() ??
          ErrorReglaNegocio(
            detail ?? Textos.operacionNoCompletada,
            detalle: detail,
          );
    case 423:
      return ErrorCuentaBloqueada(detail ?? Textos.cuentaBloqueada);
    case 429:
      final ra = r == null ? null : parseRetryAfter(r.headers);
      return ErrorDemasiadasSolicitudes(
        esLogin
            ? Textos.demasiadosIntentos
            : Textos.demasiadasSolicitudes(ra?.inSeconds),
        ra,
      );
  }
  if (status >= 500) return negocio() ?? const ErrorServidor();
  return const ErrorInesperado();
}
