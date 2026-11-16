import 'package:dio/dio.dart';

import 'error_app.dart';
import 'mapeo_errores.dart';

/// Base de los repositorios: ejecuta la petición y convierte cualquier fallo
/// en un [ErrorApp] (nunca se propaga un `DioException`).
abstract class ApiBase {
  ApiBase(this.dio);
  final Dio dio;

  Future<T> pedir<T>(
    String metodo,
    String path,
    T Function(Object? data) convertir, {
    Map<String, dynamic>? query,
    Object? data,
  }) async {
    try {
      final r = await dio.request<Object?>(
        path,
        data: data,
        queryParameters: query,
        options: Options(method: metodo),
      );
      return convertir(r.data);
    } on DioException catch (e) {
      throw mapearDioError(e);
    } on TypeError {
      throw const ErrorInesperado();
    }
  }

  Future<T> get<T>(
    String path,
    T Function(Object? data) convertir, {
    Map<String, dynamic>? query,
  }) => pedir('GET', path, convertir, query: query);

  Future<T> post<T>(
    String path,
    T Function(Object? data) convertir, {
    Object? data,
  }) => pedir('POST', path, convertir, data: data);

  static Map<String, dynamic> mapa(Object? d) => d as Map<String, dynamic>;
  static List<Map<String, dynamic>> lista(Object? d) =>
      (d as List).cast<Map<String, dynamic>>();
}
