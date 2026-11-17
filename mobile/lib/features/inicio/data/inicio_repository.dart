import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_cliente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
import '../domain/modelos_inicio.dart';

/// Lecturas de las pantallas de inicio. Lanza [ErrorApp].
class InicioRepository {
  InicioRepository(this._dio);
  final Dio _dio;

  Future<T> _get<T>(
    String path,
    T Function(Object? data) convertir, {
    Map<String, dynamic>? query,
  }) async {
    try {
      final r = await _dio.get<Object?>(path, queryParameters: query);
      return convertir(r.data);
    } on DioException catch (e) {
      throw mapearDioError(e);
    } on TypeError {
      throw const ErrorInesperado();
    }
  }

  static List<Map<String, dynamic>> _lista(Object? d) =>
      (d as List).cast<Map<String, dynamic>>();

  static int _total(Object? d) => ((d as Map)['total'] as num).toInt();

  Future<List<AsignaturaDocente>> asignaturasDocente() => _get(
    '/api/docentes/me/asignaturas',
    (d) => _lista(d).map(AsignaturaDocente.fromJson).toList(),
  );

  Future<List<MatriculaEstudiante>> matriculasEstudiante() => _get(
    '/api/estudiantes/me/matriculas',
    (d) => _lista(d).map(MatriculaEstudiante.fromJson).toList(),
  );

  Future<List<ResumenAsistenciaAsignatura>> resumenAsistenciaEstudiante() =>
      _get(
        '/api/estudiantes/me/resumen-asistencia',
        (d) => _lista(d).map(ResumenAsistenciaAsignatura.fromJson).toList(),
      );

  Future<ConteosAdmin> conteosAdmin() async {
    final r = await Future.wait([
      _get('/api/asignaturas', _total, query: {'tamano': 1}),
      _get('/api/estudiantes', _total, query: {'tamano': 1}),
      _get('/api/usuarios', (d) => (d as List).length),
    ]);
    return ConteosAdmin(asignaturas: r[0], estudiantes: r[1], usuarios: r[2]);
  }

  /// Última ejecución de la sincronización Canvas (simulada), o `null`.
  Future<SincronizacionCanvas?> ultimaSincronizacionCanvas() => _get(
    '/api/integraciones/canvas/sincronizaciones',
    (d) {
      final items = (d as Map)['items'] as List;
      return items.isEmpty
          ? null
          : SincronizacionCanvas.fromJson(items.first as Map<String, dynamic>);
    },
    query: {'pagina': 1, 'tamano': 1},
  );
}

final inicioRepositoryProvider = Provider<InicioRepository>(
  (ref) => InicioRepository(ref.watch(dioProvider)),
);

/// Sesiones de un rango de instantes UTC (`desde ≤ inicio < hasta`). Sin
/// cambios de contrato: usa `GET /api/sesiones` con sus filtros existentes.
extension SesionesDeRango on InicioRepository {
  Future<PaginaSesiones> sesionesEntre(
    DateTime desdeUtc,
    DateTime hastaUtc, {
    int tamano = 50,
  }) => _get(
    '/api/sesiones',
    (d) => PaginaSesiones.fromJson((d as Map).cast<String, dynamic>()),
    query: {
      'desde': desdeUtc.toUtc().toIso8601String(),
      'hasta': hastaUtc.toUtc().toIso8601String(),
      'pagina': 1,
      'tamano': tamano,
    },
  );
}
