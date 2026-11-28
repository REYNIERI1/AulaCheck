import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_base.dart';
import '../../../core/network/api_cliente.dart';
import '../domain/modelos_reportes.dart';

/// Reportes e historial (contrato, fases 8 y 9). Solo lectura.
class ReportesRepository extends ApiBase {
  ReportesRepository(super.dio);

  static const tamanoPagina = 20;

  /// `GET /api/estudiantes/me/asistencias` (Estudiante).
  Future<PaginaRegistros> misAsistencias({int? asignaturaId, int pagina = 1}) =>
      get(
        '/api/estudiantes/me/asistencias',
        (d) => PaginaRegistros.fromJson(ApiBase.mapa(d)),
        query: {
          'asignaturaId': ?asignaturaId,
          'pagina': pagina,
          'tamano': tamanoPagina,
        },
      );

  Future<ReporteDetallado> reporte(int asignaturaId, RangoFechas rango) => get(
    rutaReporte(asignaturaId),
    (d) => ReporteDetallado.fromJson(ApiBase.mapa(d)),
    query: rango.query,
  );

  Future<HistorialEstudiante> historial(int estudianteId, int asignaturaId) =>
      get(
        rutaHistorial(estudianteId),
        (d) => HistorialEstudiante.fromJson(ApiBase.mapa(d)),
        query: {'asignaturaId': asignaturaId},
      );

  static String rutaReporte(int asignaturaId) =>
      '/api/asignaturas/$asignaturaId/reportes/asistencia';
  static String rutaHistorial(int estudianteId) =>
      '/api/estudiantes/$estudianteId/historial-asistencia';

  // Rutas de los tres CSV del contrato.
  static String csvReporte(int asignaturaId) =>
      '${rutaReporte(asignaturaId)}-detalle.csv';
  static String csvHistorial(int estudianteId) =>
      '${rutaHistorial(estudianteId)}.csv';
  static String csvSesion(int sesionId) =>
      '/api/sesiones/$sesionId/asistencia.csv';
}

final reportesRepositoryProvider = Provider<ReportesRepository>(
  (ref) => ReportesRepository(ref.watch(dioProvider)),
);
