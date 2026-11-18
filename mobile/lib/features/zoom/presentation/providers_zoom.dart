import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../inicio/presentation/providers_inicio.dart';
import '../data/zoom_repository.dart';
import '../domain/modelos_zoom.dart';

/// Reunión simulada de la sesión (`null` si no existe).
final reunionProvider = FutureProvider.autoDispose
    .family<ReunionSimulada?, int>((ref, sesionId) {
      requiereSesion(ref);
      return ref.watch(zoomRepositoryProvider).reunion(sesionId);
    }, retry: sinReintento);

final escenariosProvider = FutureProvider.autoDispose<List<EscenarioZoom>>((
  ref,
) {
  requiereSesion(ref);
  return ref.watch(zoomRepositoryProvider).escenarios();
}, retry: sinReintento);

final participacionesProvider = FutureProvider.autoDispose
    .family<List<ParticipacionEstudiante>, int>((ref, sesionId) {
      requiereSesion(ref);
      return ref.watch(zoomRepositoryProvider).participaciones(sesionId);
    }, retry: sinReintento);

final noIdentificadosProvider = FutureProvider.autoDispose
    .family<List<ParticipanteNoIdentificado>, int>((ref, sesionId) {
      requiereSesion(ref);
      return ref.watch(zoomRepositoryProvider).noIdentificados(sesionId);
    }, retry: sinReintento);

final lineaTiempoProvider = FutureProvider.autoDispose
    .family<List<EventoLineaTiempo>, int>((ref, sesionId) {
      requiereSesion(ref);
      return ref.watch(zoomRepositoryProvider).lineaTiempo(sesionId);
    }, retry: sinReintento);

/// Tras una ingesta, vinculación o cambio de estado: refresca todo lo de Zoom.
void invalidarZoom(WidgetRef ref, int sesionId) {
  ref.invalidate(reunionProvider(sesionId));
  ref.invalidate(participacionesProvider(sesionId));
  ref.invalidate(noIdentificadosProvider(sesionId));
  ref.invalidate(lineaTiempoProvider(sesionId));
}

/// Sesiones En curso con reunión real (Jitsi) del estudiante: botón "Unirme".
final sesionesEnCursoProvider =
    FutureProvider.autoDispose<List<SesionEnCursoEstudiante>>((ref) {
      requiereSesion(ref);
      return ref.watch(zoomRepositoryProvider).sesionesEnCurso();
    }, retry: sinReintento);
