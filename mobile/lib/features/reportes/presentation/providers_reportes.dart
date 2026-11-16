import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../inicio/presentation/providers_inicio.dart';
import '../data/reportes_repository.dart';
import '../domain/modelos_reportes.dart';

/// Registros cargados del Estudiante (páginas acumuladas).
class ListaRegistros {
  const ListaRegistros({
    required this.items,
    required this.total,
    required this.pagina,
    this.cargandoMas = false,
  });

  final List<RegistroAsistencia> items;
  final int total;
  final int pagina;
  final bool cargandoMas;

  bool get hayMas => items.length < total;
}

/// Lista paginada de `me/asistencias`. El argumento es el Id de la asignatura
/// (`null` = todas).
class MisAsistenciasController extends AsyncNotifier<ListaRegistros> {
  MisAsistenciasController(this.asignaturaId);
  final int? asignaturaId;

  @override
  Future<ListaRegistros> build() async {
    requiereSesion(ref);
    final p = await ref
        .watch(reportesRepositoryProvider)
        .misAsistencias(asignaturaId: asignaturaId);
    return ListaRegistros(items: p.items, total: p.total, pagina: 1);
  }

  /// Carga la página siguiente. Sin doble envío; ante un fallo conserva la lista.
  Future<void> cargarMas() async {
    final actual = state.value;
    if (actual == null || actual.cargandoMas || !actual.hayMas) return;
    state = AsyncData(
      ListaRegistros(
        items: actual.items,
        total: actual.total,
        pagina: actual.pagina,
        cargandoMas: true,
      ),
    );
    try {
      final p = await ref
          .read(reportesRepositoryProvider)
          .misAsistencias(
            asignaturaId: asignaturaId,
            pagina: actual.pagina + 1,
          );
      if (!ref.mounted) return;
      final ids = {for (final r in actual.items) r.sesionId};
      state = AsyncData(
        ListaRegistros(
          items: [
            ...actual.items,
            ...p.items.where((r) => !ids.contains(r.sesionId)),
          ],
          total: p.items.isEmpty ? actual.items.length : p.total,
          pagina: actual.pagina + 1,
        ),
      );
    } catch (_) {
      if (!ref.mounted) return;
      state = AsyncData(
        ListaRegistros(
          items: actual.items,
          total: actual.total,
          pagina: actual.pagina,
        ),
      );
      rethrow;
    }
  }
}

final misAsistenciasProvider = AsyncNotifierProvider.autoDispose
    .family<MisAsistenciasController, ListaRegistros, int?>(
      MisAsistenciasController.new,
      retry: sinReintento,
    );

/// Filtro por asignatura de la pestaña "Asistencia" (`null` = todas).
class FiltroMiAsistencia extends Notifier<int?> {
  @override
  int? build() {
    requiereSesion(ref);
    return null;
  }

  void elegir(int? asignaturaId) => state = asignaturaId;
}

final filtroMiAsistenciaProvider =
    NotifierProvider.autoDispose<FiltroMiAsistencia, int?>(
      FiltroMiAsistencia.new,
    );

/// Rango aplicado al reporte de una asignatura.
class RangoReporte extends Notifier<RangoFechas> {
  RangoReporte(this.asignaturaId);
  final int asignaturaId;

  @override
  RangoFechas build() => RangoFechas.vacio;

  void aplicar(RangoFechas r) => state = r;
}

final rangoReporteProvider = NotifierProvider.autoDispose
    .family<RangoReporte, RangoFechas, int>(RangoReporte.new);

final reporteDetalladoProvider = FutureProvider.autoDispose
    .family<ReporteDetallado, int>((ref, asignaturaId) {
      requiereSesion(ref);
      final rango = ref.watch(rangoReporteProvider(asignaturaId));
      return ref.watch(reportesRepositoryProvider).reporte(asignaturaId, rango);
    }, retry: sinReintento);

final historialEstudianteProvider = FutureProvider.autoDispose
    .family<HistorialEstudiante, ({int estudianteId, int asignaturaId})>((
      ref,
      a,
    ) {
      requiereSesion(ref);
      return ref
          .watch(reportesRepositoryProvider)
          .historial(a.estudianteId, a.asignaturaId);
    }, retry: sinReintento);
