import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// Almacén clave-valor mínimo. Permite sustituir el almacenamiento seguro en pruebas.
abstract interface class AlmacenSeguro {
  Future<String?> leer(String clave);
  Future<void> escribir(String clave, String valor);
  Future<void> borrar(String clave);
}

/// Implementación real sobre flutter_secure_storage (Keystore en Android).
class AlmacenFlutterSecure implements AlmacenSeguro {
  AlmacenFlutterSecure([FlutterSecureStorage? storage])
    : _storage = storage ?? const FlutterSecureStorage();
  final FlutterSecureStorage _storage;

  @override
  Future<String?> leer(String clave) => _storage.read(key: clave);

  @override
  Future<void> escribir(String clave, String valor) =>
      _storage.write(key: clave, value: valor);

  @override
  Future<void> borrar(String clave) => _storage.delete(key: clave);
}

/// Implementación en memoria (para pruebas). No persiste nada.
class AlmacenEnMemoria implements AlmacenSeguro {
  AlmacenEnMemoria([Map<String, String>? inicial]) : datos = {...?inicial};
  final Map<String, String> datos;

  @override
  Future<String?> leer(String clave) async => datos[clave];

  @override
  Future<void> escribir(String clave, String valor) async =>
      datos[clave] = valor;

  @override
  Future<void> borrar(String clave) async => datos.remove(clave);
}

/// QA puede sustituirlo por [AlmacenEnMemoria].
final almacenSeguroProvider = Provider<AlmacenSeguro>(
  (ref) => AlmacenFlutterSecure(),
);
