import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../auth/data/auth_repository.dart';
import '../../auth/domain/modelos_auth.dart';
import '../../auth/presentation/sesion_controller.dart';
import '../../../core/network/error_app.dart';
import '../data/inicio_repository.dart';
import '../../../core/time/reloj.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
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

/// Total de sesiones de hoy (hora local convertida a UTC). `null` si no se
/// pudo consultar: la tarjeta muestra "—" sin afectar al resto del inicio.
final sesionesHoyProvider = FutureProvider.autoDispose<int>((ref) {
  requiereSesion(ref);
  final ahora = ref.watch(relojProvider).ahoraUtc().toLocal();
  final inicio = DateTime(ahora.year, ahora.month, ahora.day);
  final fin = DateTime(ahora.year, ahora.month, ahora.day + 1);
  return ref
      .watch(inicioRepositoryProvider)
      .sesionesEntre(inicio, fin, tamano: 1)
      .then((p) => p.total);
}, retry: sinReintento);

/// Sesiones de los últimos 30 días del Docente (más recientes primero, máx. 5).
final sesionesRecientesProvider = FutureProvider.autoDispose<List<SesionClase>>(
  (ref) async {
    requiereSesion(ref);
    final ahora = ref.watch(relojProvider).ahoraUtc();
    final p = await ref
        .watch(inicioRepositoryProvider)
        .sesionesEntre(
          ahora.subtract(const Duration(days: 30)),
          ahora.add(const Duration(days: 1)),
        );
    final l = [...p.items]
      ..sort((a, b) => b.inicioProgramadoUtc.compareTo(a.inicioProgramadoUtc));
    return l.take(5).toList();
  },
  retry: sinReintento,
);
