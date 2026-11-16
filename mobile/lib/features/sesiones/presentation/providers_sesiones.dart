import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../auth/domain/modelos_auth.dart';
import '../../auth/presentation/sesion_controller.dart';
import '../../inicio/presentation/providers_inicio.dart';
import '../data/sesiones_repository.dart';
import '../domain/modelos_sesiones.dart';

/// `true` si el usuario actual es Administrador (edita parámetros y confirma
/// sesiones cortas). Solo es presentación: la API valida el rol.
final esAdministradorProvider = Provider<bool>(
  (ref) => ref.watch(usuarioActualProvider)?.rol == Rol.administrador,
);

/// Prefijo de las rutas del rol actual (`/docente` o `/admin`).
final prefijoRolProvider = Provider<String>(
  (ref) => ref.watch(esAdministradorProvider) ? '/admin' : '/docente',
);

/// Todas las asignaturas (pantalla del Administrador).
final asignaturasProvider = FutureProvider.autoDispose<List<Asignatura>>((ref) {
  requiereSesion(ref);
  return ref.watch(sesionesRepositoryProvider).asignaturas();
}, retry: sinReintento);

final asignaturaProvider = FutureProvider.autoDispose.family<Asignatura, int>((
  ref,
  id,
) {
  requiereSesion(ref);
  return ref.watch(sesionesRepositoryProvider).asignatura(id);
}, retry: sinReintento);

final sesionProvider = FutureProvider.autoDispose.family<SesionClase, int>((
  ref,
  id,
) {
  requiereSesion(ref);
  return ref.watch(sesionesRepositoryProvider).sesion(id);
}, retry: sinReintento);

final auditoriaSesionProvider = FutureProvider.autoDispose
    .family<List<AuditoriaSesion>, int>((ref, id) {
      requiereSesion(ref);
      return ref.watch(sesionesRepositoryProvider).auditoria(id);
    }, retry: sinReintento);

final parametrosProvider = FutureProvider.autoDispose
    .family<ParametrosAsistencia, int>((ref, asignaturaId) {
      requiereSesion(ref);
      return ref.watch(sesionesRepositoryProvider).parametros(asignaturaId);
    }, retry: sinReintento);

final matriculasActivasProvider = FutureProvider.autoDispose
    .family<List<MatriculaAsignatura>, int>((ref, asignaturaId) {
      requiereSesion(ref);
      return ref
          .watch(sesionesRepositoryProvider)
          .matriculasActivas(asignaturaId);
    }, retry: sinReintento);

/// Filtro de estado de la lista de sesiones de una asignatura (`null` = todas).
class FiltroSesiones extends Notifier<String?> {
  FiltroSesiones(this.asignaturaId);
  final int asignaturaId;

  @override
  String? build() => null;

  void elegir(String? estado) => state = estado;
}

final filtroSesionesProvider = NotifierProvider.autoDispose
    .family<FiltroSesiones, String?, int>(FiltroSesiones.new);

/// Sesiones cargadas de una asignatura (páginas acumuladas).
class ListaSesiones {
  const ListaSesiones({
    required this.items,
    required this.total,
    required this.pagina,
    this.cargandoMas = false,
  });

  final List<SesionClase> items;
  final int total;
  final int pagina;
  final bool cargandoMas;

  bool get hayMas => items.length < total;
}

class ListaSesionesController extends AsyncNotifier<ListaSesiones> {
  ListaSesionesController(this.asignaturaId);
  final int asignaturaId;

  @override
  Future<ListaSesiones> build() async {
    requiereSesion(ref);
    final filtro = ref.watch(filtroSesionesProvider(asignaturaId));
    final p = await ref
        .watch(sesionesRepositoryProvider)
        .sesiones(asignaturaId: asignaturaId, estado: filtro);
    return ListaSesiones(items: p.items, total: p.total, pagina: 1);
  }

  /// Carga la página siguiente y la agrega. Sin doble envío.
  Future<void> cargarMas() async {
    final actual = state.value;
    if (actual == null || actual.cargandoMas || !actual.hayMas) return;
    state = AsyncData(
      ListaSesiones(
        items: actual.items,
        total: actual.total,
        pagina: actual.pagina,
        cargandoMas: true,
      ),
    );
    try {
      final p = await ref
          .read(sesionesRepositoryProvider)
          .sesiones(
            asignaturaId: asignaturaId,
            estado: ref.read(filtroSesionesProvider(asignaturaId)),
            pagina: actual.pagina + 1,
          );
      if (!ref.mounted) return;
      final ids = {for (final s in actual.items) s.id};
      state = AsyncData(
        ListaSesiones(
          items: [
            ...actual.items,
            ...p.items.where((s) => !ids.contains(s.id)),
          ],
          // Si la página vino vacía, no hay más que pedir.
          total: p.items.isEmpty ? actual.items.length : p.total,
          pagina: actual.pagina + 1,
        ),
      );
    } catch (_) {
      // La lista se conserva; la pantalla muestra el error.
      if (!ref.mounted) return;
      state = AsyncData(
        ListaSesiones(
          items: actual.items,
          total: actual.total,
          pagina: actual.pagina,
        ),
      );
      rethrow;
    }
  }
}

final listaSesionesProvider = AsyncNotifierProvider.autoDispose
    .family<ListaSesionesController, ListaSesiones, int>(
      ListaSesionesController.new,
      retry: sinReintento,
    );
