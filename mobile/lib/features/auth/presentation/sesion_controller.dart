import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../core/network/error_app.dart';
import '../../../core/storage/sesion_segura.dart';
import '../../../core/time/reloj.dart';
import '../data/auth_repository.dart';
import '../domain/modelos_auth.dart';
import 'bienvenida.dart';

/// Estado de la sesión que observa el router.
sealed class EstadoSesion {
  const EstadoSesion();
}

/// Leyendo el almacenamiento o verificando con `GET /api/auth/me` (splash).
class SesionCargando extends EstadoSesion {
  const SesionCargando();
}

/// La verificación del splash falló por red o 5xx. El token NO se borra.
class SesionErrorVerificacion extends EstadoSesion {
  const SesionErrorVerificacion(this.error);
  final ErrorApp error;
}

class SesionNoAutenticada extends EstadoSesion {
  const SesionNoAutenticada({this.motivo});

  /// Aviso para mostrar en el login (sesión finalizada, expirada, etc.).
  final String? motivo;
}

class SesionAutenticada extends EstadoSesion {
  const SesionAutenticada(this.sesion);
  final SesionGuardada sesion;
}

class SesionController extends Notifier<EstadoSesion> {
  /// Margen antes de la expiración efectiva para cerrar la sesión.
  static const margen = Duration(seconds: 60);

  Timer? _timer;
  Future<void>? _cierreEnCurso;
  CancelToken _cancel = CancelToken();
  bool _logoutAllEnCurso = false;

  AuthRepository get _repo => ref.read(authRepositoryProvider);
  SesionSegura get _almacen => ref.read(sesionSeguraProvider);
  DateTime _ahora() => ref.read(relojProvider).ahoraUtc();

  @override
  EstadoSesion build() {
    ref.onDispose(() => _timer?.cancel());
    Future.microtask(_restaurar);
    return const SesionCargando();
  }

  /// Sesión activa (o `null`).
  SesionGuardada? get actual => switch (state) {
    SesionAutenticada(:final sesion) => sesion,
    _ => null,
  };

  CancelToken get cancelToken => _cancel;

  void _emitir(EstadoSesion e) {
    if (ref.mounted) state = e;
  }

  /// Splash: lee el token, comprueba `exp` y confirma con `GET /api/auth/me`.
  Future<void> _restaurar() async {
    final s = await _almacen.leer();
    if (s == null || s.vencida(_ahora(), margen: margen)) {
      await _almacen.borrar();
      _emitir(const SesionNoAutenticada());
      return;
    }
    try {
      final perfil = await _repo.me(token: s.accessToken);
      final usuario = perfil.usuario;
      if (usuario.rol == null) {
        await _almacen.borrar();
        _emitir(const SesionNoAutenticada(motivo: Textos.rolNoValido));
        return;
      }
      final nueva = s.conUsuario(usuario);
      await _almacen.guardar(nueva);
      _activar(nueva);
    } on ErrorSesionFinalizada {
      await _almacen.borrar();
      _emitir(const SesionNoAutenticada(motivo: Textos.sesionFinalizada));
    } on ErrorApp catch (e) {
      _emitir(SesionErrorVerificacion(e));
    } catch (_) {
      _emitir(const SesionErrorVerificacion(ErrorInesperado()));
    }
  }

  /// Botón "Reintentar" del splash.
  Future<void> reintentarVerificacion() async {
    if (state is! SesionErrorVerificacion) return;
    _emitir(const SesionCargando());
    await _restaurar();
  }

  /// Lanza [ErrorApp] si falla; el formulario muestra el mensaje.
  Future<void> iniciarSesion(String email, String password) async {
    await _cierreEnCurso;
    final recibido = _ahora();
    final r = await _repo.login(LoginRequest(email: email, password: password));
    if (r.user.rol == null) {
      unawaited(_repo.logout(r.accessToken));
      throw const ErrorRolNoValido();
    }
    final s = SesionGuardada(
      accessToken: r.accessToken,
      expiresAtUtc: r.expiracionEfectiva(recibido),
      user: r.user,
    );
    await _almacen.guardar(s);
    ref.read(bienvenidaPendienteProvider.notifier).activar();
    _activar(s);
  }

  void _activar(SesionGuardada s) {
    _timer?.cancel();
    final espera = s.expiresAtUtc.subtract(margen).difference(_ahora());
    _timer = Timer(
      espera.isNegative ? Duration.zero : espera,
      () => cerrarSesionLocal(motivo: Textos.sesionExpirada),
    );
    _emitir(SesionAutenticada(s));
  }

  /// Cierre local idempotente y single-flight. No llama al servidor.
  Future<void> cerrarSesionLocal({String? motivo}) {
    final enCurso = _cierreEnCurso;
    if (enCurso != null) return enCurso;
    if (state is SesionNoAutenticada) return Future.value();
    final f = _cerrar(motivo);
    _cierreEnCurso = f;
    return f.whenComplete(() => _cierreEnCurso = null);
  }

  Future<void> _cerrar(String? motivo) async {
    _timer?.cancel();
    _cancel.cancel('sesion-cerrada');
    _cancel = CancelToken();
    _emitir(SesionNoAutenticada(motivo: motivo));
    await _almacen.borrar();
  }

  /// Lo llama el interceptor ante un 401 en una ruta protegida.
  Future<void> alRecibir401(String tokenUsado) async {
    if (actual?.accessToken != tokenUsado) return;
    await cerrarSesionLocal(
      motivo: _logoutAllEnCurso ? null : Textos.sesionFinalizada,
    );
  }

  /// Lo llama el interceptor si el token venció localmente.
  Future<void> expirarLocal() =>
      cerrarSesionLocal(motivo: Textos.sesionExpirada);

  /// "Cerrar sesión": borra la sesión local siempre y avisa al servidor sin esperar.
  Future<void> cerrarSesion() async {
    final s = actual;
    if (s == null) return;
    await cerrarSesionLocal();
    unawaited(_repo.logout(s.accessToken));
  }

  /// "Cerrar todas las sesiones". Lanza [ErrorCerrarTodas] si no hay confirmación
  /// del servidor; en ese caso la sesión local se conserva.
  Future<void> cerrarTodasLasSesiones() async {
    final s = actual;
    if (s == null) return;
    _logoutAllEnCurso = true;
    try {
      switch (await _repo.logoutAll(s.accessToken)) {
        case CierreRemoto.confirmado:
          await cerrarSesionLocal(motivo: Textos.sesionCerradaTodas);
        case CierreRemoto.tokenYaInvalido:
          await cerrarSesionLocal(motivo: Textos.sesionFinalizada);
        case CierreRemoto.sinConfirmar:
          throw const ErrorCerrarTodas();
      }
    } finally {
      _logoutAllEnCurso = false;
    }
  }

  /// Al volver del segundo plano.
  void verificarExpiracion() {
    final s = actual;
    if (s != null && s.vencida(_ahora(), margen: margen)) {
      cerrarSesionLocal(motivo: Textos.sesionExpirada);
    }
  }
}

final sesionControllerProvider =
    NotifierProvider<SesionController, EstadoSesion>(SesionController.new);

/// Usuario de la sesión actual. Los providers de datos dependen de él para
/// descartarse al cambiar de sesión.
final usuarioActualProvider = Provider<UsuarioActual?>((ref) {
  final s = ref.watch(sesionControllerProvider);
  return s is SesionAutenticada ? s.sesion.user : null;
});
