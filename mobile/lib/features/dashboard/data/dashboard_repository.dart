import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_base.dart';
import '../../../core/network/api_cliente.dart';
import '../../inicio/presentation/providers_inicio.dart';
import '../domain/modelos_dashboard.dart';

/// Reporte de asistencia de una asignatura (contrato, Fase 9).
class DashboardRepository extends ApiBase {
  DashboardRepository(super.dio);

  Future<ReporteAsignatura> reporte(int asignaturaId) => get(
    '/api/asignaturas/$asignaturaId/reportes/asistencia',
    (d) => ReporteAsignatura.fromJson(ApiBase.mapa(d)),
  );
}

final dashboardRepositoryProvider = Provider<DashboardRepository>(
  (ref) => DashboardRepository(ref.watch(dioProvider)),
);

final reporteAsignaturaProvider = FutureProvider.autoDispose
    .family<ReporteAsignatura, int>((ref, id) {
      requiereSesion(ref);
      return ref.watch(dashboardRepositoryProvider).reporte(id);
    }, retry: sinReintento);
