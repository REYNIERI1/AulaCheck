import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:local_auth/local_auth.dart';

import '../../../core/storage/almacen_seguro.dart';

/// Verificación biométrica del dispositivo (huella o rostro, según el teléfono).
abstract interface class Biometria {
  /// `true` si el teléfono tiene biometría configurada y la app puede usarla.
  Future<bool> disponible();

  /// Pide la huella o el rostro. `true` solo si la persona se verificó.
  Future<bool> autenticar(String motivo);
}

class BiometriaDispositivo implements Biometria {
  BiometriaDispositivo([LocalAuthentication? auth])
    : _auth = auth ?? LocalAuthentication();
  final LocalAuthentication _auth;

  @override
  Future<bool> disponible() async {
    try {
      if (!await _auth.isDeviceSupported()) return false;
      if (!await _auth.canCheckBiometrics) return false;
      return (await _auth.getAvailableBiometrics()).isNotEmpty;
    } catch (_) {
      // Sin plugin (pruebas) o sin hardware: no se ofrece.
      return false;
    }
  }

  @override
  Future<bool> autenticar(String motivo) async {
    try {
      return await _auth.authenticate(
        localizedReason: motivo,
        biometricOnly: true,
        persistAcrossBackgrounding: true,
      );
    } catch (_) {
      return false;
    }
  }
}

final biometriaProvider = Provider<Biometria>((ref) => BiometriaDispositivo());

/// Correo y contraseña guardados para entrar con huella o rostro (opción elegida por el usuario).
/// Se guardan en el almacén seguro del teléfono (cifrado por Android Keystore) y solo se leen
/// después de verificar la biometría. Nunca se registran en logs.
class CredencialesBiometria {
  CredencialesBiometria(this._almacen);
  final AlmacenSeguro _almacen;

  static const kCorreo = 'bio_correo';
  static const kClave = 'bio_clave';

  Future<bool> activadas() async =>
      (await _almacen.leer(kCorreo)) != null &&
      (await _almacen.leer(kClave)) != null;

  Future<void> guardar(String correo, String clave) async {
    await _almacen.escribir(kCorreo, correo);
    await _almacen.escribir(kClave, clave);
  }

  Future<(String, String)?> leer() async {
    final c = await _almacen.leer(kCorreo);
    final p = await _almacen.leer(kClave);
    return (c == null || p == null) ? null : (c, p);
  }

  Future<void> borrar() async {
    await _almacen.borrar(kCorreo);
    await _almacen.borrar(kClave);
  }
}

final credencialesBiometriaProvider = Provider<CredencialesBiometria>(
  (ref) => CredencialesBiometria(ref.watch(almacenSeguroProvider)),
);

/// Si el botón "Entrar con huella o rostro" debe verse: biometría disponible y credenciales guardadas.
final ingresoBiometricoProvider = FutureProvider.autoDispose<bool>((ref) async {
  final cred = ref.watch(credencialesBiometriaProvider);
  if (!await cred.activadas()) return false;
  return ref.watch(biometriaProvider).disponible();
});

/// Credenciales del último inicio de sesión con contraseña, en memoria, para ofrecer activar la
/// biometría una sola vez después del login. Se descartan al responder.
class OfertaBiometria extends Notifier<(String, String)?> {
  @override
  (String, String)? build() => null;

  void ofrecer(String correo, String clave) => state = (correo, clave);
  void descartar() => state = null;
}

final ofertaBiometriaProvider =
    NotifierProvider<OfertaBiometria, (String, String)?>(OfertaBiometria.new);
