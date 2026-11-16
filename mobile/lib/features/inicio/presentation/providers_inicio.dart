import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../auth/data/auth_repository.dart';
import '../../auth/domain/modelos_auth.dart';
import '../../auth/presentation/sesion_controller.dart';
import '../../../core/network/error_app.dart';
import '../data/inicio_repository.dart';
import '../domain/modelos_inicio.dart';

/// Sin reintentos automáticos: la UI ofrece "Reintentar".
Duration? sinReintento(int intento, Object error) => null;

/// Todos dependen del usuario actual, así que se descartan al cambiar de sesión.
int? _usuarioId(Ref ref) =>
    ref.watch(usuarioActualProvider.select((u) => u?.id));

final perfilProvider = FutureProvider.autoDispose<PerfilResponse>((ref) {
  _requiereSesion(ref);
  return ref.watch(authRepositoryProvider).me();
}, retry: sinReintento);

final asignaturasDocenteProvider =
    FutureProvider.autoDispose<List<AsignaturaDocente>>((ref) {
      _requiereSesion(ref);
      return ref.watch(inicioRepositoryProvider).asignaturasDocente();
    }, retry: sinReintento);

final matriculasEstudianteProvider =
    FutureProvider.autoDispose<List<MatriculaEstudiante>>((ref) {
      _requiereSesion(ref);
      return ref.watch(inicioRepositoryProvider).matriculasEstudiante();
    }, retry: sinReintento);

final resumenAsistenciaProvider =
    FutureProvider.autoDispose<List<ResumenAsistenciaAsignatura>>((ref) {
      _requiereSesion(ref);
      return ref.watch(inicioRepositoryProvider).resumenAsistenciaEstudiante();
    }, retry: sinReintento);

final conteosAdminProvider = FutureProvider.autoDispose<ConteosAdmin>((ref) {
  _requiereSesion(ref);
  return ref.watch(inicioRepositoryProvider).conteosAdmin();
}, retry: sinReintento);

final ultimaSincronizacionProvider =
    FutureProvider.autoDispose<SincronizacionCanvas?>((ref) {
      _requiereSesion(ref);
      return ref.watch(inicioRepositoryProvider).ultimaSincronizacionCanvas();
    }, retry: sinReintento);

/// Sin sesión no se consulta la API (evita peticiones durante el cierre).
void _requiereSesion(Ref ref) {
  if (_usuarioId(ref) == null) throw const ErrorCancelado();
}

/// Igual que el anterior, para los providers de otras features.
void requiereSesion(Ref ref) => _requiereSesion(ref);
