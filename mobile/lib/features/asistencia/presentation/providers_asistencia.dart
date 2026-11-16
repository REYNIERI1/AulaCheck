import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../dashboard/data/dashboard_repository.dart';
import '../../inicio/presentation/providers_inicio.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../../zoom/presentation/providers_zoom.dart';
import '../data/asistencia_repository.dart';
import '../domain/modelos_asistencia.dart';

/// Vista previa (sesión Finalizada): no escribe nada en el servidor.
final vistaPreviaProvider = FutureProvider.autoDispose
    .family<AsistenciaSesion, int>((ref, sesionId) {
      requiereSesion(ref);
      return ref.watch(asistenciaRepositoryProvider).vistaPrevia(sesionId);
    }, retry: sinReintento);

/// Lista y resumen (sesión Procesada).
final asistenciaProvider = FutureProvider.autoDispose
    .family<AsistenciaSesion, int>((ref, sesionId) {
      requiereSesion(ref);
      return ref.watch(asistenciaRepositoryProvider).asistencia(sesionId);
    }, retry: sinReintento);

/// Historial de ajustes de un estudiante en una sesión.
final ajustesProvider = FutureProvider.autoDispose
    .family<List<AjusteAsistencia>, ({int sesionId, int estudianteId})>((
      ref,
      a,
    ) {
      requiereSesion(ref);
      return ref
          .watch(asistenciaRepositoryProvider)
          .ajustes(a.sesionId, a.estudianteId);
    }, retry: sinReintento);

/// Tras procesar, recalcular, ajustar o cambiar el estado de la sesión:
/// refresca todo lo que depende de ella.
void invalidarSesion(
  WidgetRef ref, {
  required int sesionId,
  int? asignaturaId,
}) {
  ref.invalidate(sesionProvider(sesionId));
  ref.invalidate(auditoriaSesionProvider(sesionId));
  ref.invalidate(vistaPreviaProvider(sesionId));
  ref.invalidate(asistenciaProvider(sesionId));
  invalidarZoom(ref, sesionId);
  if (asignaturaId != null) {
    ref.invalidate(listaSesionesProvider(asignaturaId));
    ref.invalidate(reporteAsignaturaProvider(asignaturaId));
  }
}
