import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/auth/domain/modelos_auth.dart';
import 'almacen_seguro.dart';

/// Sesión persistida en el almacenamiento seguro. Nunca en SharedPreferences.
class SesionSegura {
  SesionSegura(this._almacen);
  final AlmacenSeguro _almacen;

  static const kToken = 'aulacheck.accessToken';
  static const kExpiraEn = 'aulacheck.expiresAtUtc';
  static const kUsuario = 'aulacheck.user';
  static const claves = [kToken, kExpiraEn, kUsuario];

  Future<void> guardar(SesionGuardada s) async {
    await _almacen.escribir(kToken, s.accessToken);
    await _almacen.escribir(
      kExpiraEn,
      s.expiresAtUtc.toUtc().toIso8601String(),
    );
    await _almacen.escribir(kUsuario, jsonEncode(s.user.toJson()));
  }

  /// `null` si no hay sesión o está incompleta o corrupta.
  Future<SesionGuardada?> leer() async {
    try {
      final token = await _almacen.leer(kToken);
      final exp = await _almacen.leer(kExpiraEn);
      final user = await _almacen.leer(kUsuario);
      if (token == null || exp == null || user == null) return null;
      return SesionGuardada(
        accessToken: token,
        expiresAtUtc: DateTime.parse(exp).toUtc(),
        user: UsuarioActual.fromJson(jsonDecode(user) as Map<String, dynamic>),
      );
    } catch (_) {
      return null;
    }
  }

  /// Borra todas las claves. Idempotente.
  Future<void> borrar() async {
    for (final c in claves) {
      try {
        await _almacen.borrar(c);
      } catch (_) {
        // Se intenta borrar el resto de claves igualmente.
      }
    }
  }
}

final sesionSeguraProvider = Provider<SesionSegura>(
  (ref) => SesionSegura(ref.watch(almacenSeguroProvider)),
);
